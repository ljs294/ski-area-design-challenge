// Task 4.16 commit 3 (owner 2026-12-06, symbol gate): the snow guns' map pins (SnowGunIconsView). Each quad shows one cell
// of the pin atlas (tools/ui-parity/gun-icons.mjs: every pin baked whole in its final colours), faded by the vertex colour's
// alpha (the distance fade). Drawn after post-processing by the view's own pass, so the day's grading and the night's
// exposure never touch the status colours. No depth test: a pin is drawn whole or not at all (the view leaves out the ones
// the ground hides), so a tree in front never cuts a piece out of one.
Shader "MountainPlanner/SnowGunPins"
{
    Properties
    {
        _MainTex ("Pin atlas", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Overlay" }
        Pass
        {
            Name "SnowGunPins"
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; half4 colour : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 colour : COLOR; float2 uv : TEXCOORD0; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformWorldToHClip(TransformObjectToWorld(v.positionOS.xyz));
                o.colour = v.colour;
                o.uv = v.uv;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half4 t = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                half a = t.a * i.colour.a;
                return half4(t.rgb * a, a);   // premultiplied
            }
            ENDHLSL
        }
    }
}
