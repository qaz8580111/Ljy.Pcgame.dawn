Shader "Dawn/GoldSrc/BspAtlas"
{
    Properties
    {
        _MainTex ("Base texture", 2D) = "white" {}
        _BspAtlas ("BSP light atlas", 2D) = "white" {}
        _LadderCutout ("Ladder alpha cutout", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            sampler2D _MainTex, _BspAtlas;
            float _LadderCutout;
            struct App { float4 vertex : POSITION; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; };
            struct Varyings { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; UNITY_FOG_COORDS(2) };
            Varyings vert(App v)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.uv2 = v.uv2;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }
            fixed4 frag(Varyings i) : SV_Target
            {
                fixed4 baseColor = tex2D(_MainTex, i.uv);
                if (_LadderCutout > 0.5) clip(baseColor.a - 0.5);
                fixed4 c = fixed4(baseColor.rgb * tex2D(_BspAtlas, i.uv2).rgb, 1);
                UNITY_APPLY_FOG(i.fogCoord, c);
                return c;
            }
            ENDCG
        }
    }
    Fallback "VertexLit"
}