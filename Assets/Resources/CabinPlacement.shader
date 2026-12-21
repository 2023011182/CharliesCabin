Shader "CharliesCabin/PlacementPreview"
{
    Properties
    {
        _Color ("Glaze", Color) = (0.27, 0.98, 0.80, 0.34)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        ZWrite Off
        Cull Back
        ZTest LEqual
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            fixed4 _Color;
            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                half rim : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                half3 viewDir = normalize(ObjSpaceViewDir(v.vertex));
                half edge = 1.0h - saturate(dot(v.normal, viewDir));
                o.rim = edge * edge;
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                return fixed4(lerp(_Color.rgb, fixed3(1, 1, .85), i.rim),
                    saturate(_Color.a + i.rim * .50h));
            }
            ENDCG
        }
    }
}
