using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace CharliesCabin
{
    // Two independently checksummed generations. Only the unprotected slot is
    // overwritten, so an interrupted or failed write leaves the accepted save intact.
    internal sealed class CabinStorage
    {
        internal const int MaximumPayloadBytes = 256 * 1024;
        private const int MaximumFileBytes = 2 * 1024 * 1024;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private readonly string directory;
        private int acceptedSlot = -1;
        private long acceptedGeneration;
        private long observedGeneration;

        internal bool HadError { get; private set; }

        [Serializable]
        private sealed class Record
        {
            public int version;
            public long generation;
            public string payload;
            public string checksum;
            internal int Slot;
        }

        internal CabinStorage(string directory)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(directory)) this.directory = Path.GetFullPath(directory);
            }
            catch (Exception) { HadError = true; }
            if (this.directory == null) HadError = true;
        }

        internal string Load(Func<string, bool> accept)
        {
            HadError = false;
            if (directory == null || accept == null || File.Exists(directory)) { HadError = true; return null; }
            Record[] records = ReadSlots(out bool degraded, out _);
            HadError = degraded;
            Record newest = Newest(records);
            if (newest == null) return null; // A brand-new empty directory is normal.
            observedGeneration = Math.Max(observedGeneration, newest.generation);
            for (int attempt = 0; attempt < 2; attempt++)
            {
                Record record = attempt == 0 ? newest : records[1 - newest.Slot];
                if (record == null) continue;
                bool accepted;
                try { accepted = accept(record.payload); }
                catch (Exception) { accepted = false; }
                if (!accepted) { HadError = true; continue; }
                acceptedSlot = record.Slot;
                acceptedGeneration = record.generation;
                return record.payload;
            }
            HadError = true;
            return null;
        }

        internal bool Save(string payload)
        {
            HadError = false;
            try
            {
                if (directory == null || payload == null || Utf8.GetByteCount(payload) > MaximumPayloadBytes)
                    throw new InvalidDataException("Invalid or oversized workshop payload.");
                Record[] records = ReadSlots(out _, out bool unreadable);
                // Do not overwrite an inaccessible slot whose generation is unknown.
                if (unreadable) throw new IOException("An existing workshop slot cannot be read.");
                Record newest = Newest(records);
                long generation = Math.Max(observedGeneration, newest == null ? 0L : newest.generation);
                if (generation == long.MaxValue) throw new InvalidDataException("Workshop generation overflow.");
                int protectedSlot = newest == null ? -1 : newest.Slot;
                // A newer checksum-valid record may have failed semantic validation.
                // Keep the older record that the application actually accepted.
                if (acceptedSlot >= 0 && records[acceptedSlot] != null &&
                    records[acceptedSlot].generation == acceptedGeneration) protectedSlot = acceptedSlot;
                int slot = protectedSlot < 0 ? 0 : 1 - protectedSlot;
                var record = new Record { version = 1, generation = generation + 1, payload = payload };
                record.checksum = Checksum(record);
                byte[] bytes = Utf8.GetBytes(JsonUtility.ToJson(record));
                if (bytes.Length > MaximumFileBytes) throw new InvalidDataException("Oversized workshop record.");
                Directory.CreateDirectory(directory);
                using (var stream = new FileStream(SlotPath(slot), FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                acceptedSlot = slot;
                acceptedGeneration = record.generation;
                observedGeneration = record.generation;
                HadError = false;
                return true;
            }
            catch (Exception)
            {
                HadError = true;
                return false;
            }
        }

        private string SlotPath(int slot) => Path.Combine(directory, "workshop-" + slot + ".json");

        private Record[] ReadSlots(out bool degraded, out bool unreadable)
        {
            degraded = false;
            unreadable = false;
            return new[] { ReadRecord(0, ref degraded, ref unreadable), ReadRecord(1, ref degraded, ref unreadable) };
        }

        private Record ReadRecord(int slot, ref bool degraded, ref bool unreadable)
        {
            byte[] bytes;
            try
            {
                using (var stream = new FileStream(SlotPath(slot), FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (stream.Length <= 0 || stream.Length > MaximumFileBytes)
                    { degraded = true; return null; }
                    bytes = new byte[(int)stream.Length];
                    int offset = 0;
                    while (offset < bytes.Length)
                    {
                        int count = stream.Read(bytes, offset, bytes.Length - offset);
                        if (count == 0) { degraded = true; return null; }
                        offset += count;
                    }
                    if (stream.ReadByte() != -1) { degraded = true; return null; }
                }
            }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
            catch (Exception) { degraded = true; unreadable = true; return null; }
            try
            {
                Record record = JsonUtility.FromJson<Record>(Utf8.GetString(bytes));
                if (record == null || record.version != 1 || record.generation <= 0 || record.payload == null ||
                    Utf8.GetByteCount(record.payload) > MaximumPayloadBytes ||
                    !string.Equals(record.checksum, Checksum(record), StringComparison.Ordinal))
                { degraded = true; return null; }
                record.Slot = slot;
                return record;
            }
            catch (Exception) { degraded = true; return null; }
        }

        private static Record Newest(Record[] records)
        {
            if (records[0] == null) return records[1];
            if (records[1] == null) return records[0];
            return records[0].generation >= records[1].generation ? records[0] : records[1];
        }

        private static string Checksum(Record record)
        {
            string content = record.version.ToString(CultureInfo.InvariantCulture) + "\n" +
                record.generation.ToString(CultureInfo.InvariantCulture) + "\n" + record.payload;
            using (SHA256 algorithm = SHA256.Create())
                return BitConverter.ToString(algorithm.ComputeHash(Utf8.GetBytes(content))).Replace("-", string.Empty);
        }
    }
}
