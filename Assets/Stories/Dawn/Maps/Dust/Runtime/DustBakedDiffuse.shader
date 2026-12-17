Shader "Dust/BakedDiffuse"
{
    Properties
    {
        _MainTex ("Diffuse (RGBA)", 2D) = "white" {}
        _AtlasTex ("Baked light atlas", 2D) = "white" {}
        _Tint ("Tint", Color) = (1,1,1,1)
        _Cutoff ("Alpha cutoff", Range(0,1)) = 0.5
        _DepthOffset ("Decal depth offset", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            ZWrite On
            Cull Back
            Offset [_DepthOffset], [_DepthOffset]

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma shader_feature_local _ DUST_CUTOUT
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            sampler2D _AtlasTex;
            float4 _Tint;
            float _Cutoff;

            struct VertexInput { float4 vertex : POSITION; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; };
            struct VertexOutput { float4 position : SV_POSITION; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; };

            VertexOutput vert(VertexInput v)
            {
                VertexOutput o;
                o.position = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.uv2 = v.uv2;
                return o;
            }

            float4 frag(VertexOutput i) : SV_Target
            {
                float4 diffuse = tex2D(_MainTex, i.uv) * _Tint;
                #if defined(DUST_CUTOUT)
                    clip(diffuse.a - _Cutoff);
                #endif
                // UV2 直接读取已烘焙 PNG；不走 Unity 自动光照贴图解码。
                return float4(diffuse.rgb * tex2D(_AtlasTex, i.uv2).rgb, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
