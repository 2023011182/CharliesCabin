using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

[RequireComponent(typeof(XRGrabInteractable), typeof(BoxCollider))]
public sealed class CakeCompression : MonoBehaviour
{
    [SerializeField] private MeshRenderer cakeVisual;
    [SerializeField, Range(0f, 0.95f)] private float squeezeThreshold = 0.65f;
    [SerializeField, Range(0.2f, 0.95f)] private float minimumThickness = 0.45f;
    [SerializeField, Min(0.1f)] private float compressionSpeed = 5f;

    private XRGrabInteractable grab;
    private BoxCollider cakeCollider;
    private Transform visualTransform;
    private Vector3 originalScale;
    private Vector3 originalColliderSize;
    private float compression;

    private void Awake()
    {
        grab = GetComponent<XRGrabInteractable>();
        cakeCollider = GetComponent<BoxCollider>();
        visualTransform = cakeVisual.transform;
        originalScale = visualTransform.localScale;
        originalColliderSize = cakeCollider.size;

        var appearance = new MaterialPropertyBlock();
        cakeVisual.GetPropertyBlock(appearance);
        appearance.SetColor("_Color", new Color(1f, 0.79f, 0.48f));
        cakeVisual.SetPropertyBlock(appearance);
    }

    private void LateUpdate()
    {
        if (!grab.isSelected)
            return;

        float grip = 0f;
        foreach (var interactor in grab.interactorsSelecting)
        {
            if (interactor is XRBaseControllerInteractor controllerInteractor &&
                controllerInteractor.xrController != null)
            {
                grip = Mathf.Max(grip, controllerInteractor.xrController.selectInteractionState.value);
            }
        }

        float target = Mathf.InverseLerp(squeezeThreshold, 1f, grip);
        if (target <= compression)
            return;

        compression = Mathf.MoveTowards(compression, target, compressionSpeed * Time.deltaTime);
        float width = Mathf.Lerp(1f, 1.18f, compression);
        float height = Mathf.Lerp(1f, minimumThickness, compression);
        var shape = new Vector3(width, height, width);

        visualTransform.localScale = Vector3.Scale(originalScale, shape);
        cakeCollider.size = Vector3.Scale(originalColliderSize, shape);
    }
}
