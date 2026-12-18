// Bug Bash 2 BB123 part 2: the snowmaking maps' lines (Analysis > Snowmaking). NetworkLine's mesh rules (one mesh, coloured
// per vertex, drawn over the ground in the mesh's own order, never cut by a ridge), plus patterns worked out here so the mesh
// is never rebuilt for them: each vertex carries (distance along its line in screen pixels, side -1..1, half width in
// pixels, pattern). Pattern 0 plain; +1 / -1 white chevrons with a dark edge moving along / against the line (the way the
// water flows); 2 red and white diagonal hatching (over the pipe limit); 3 dashes (no water reaches).
Shader "MountainPlanner/SnowFlowLine"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-5" }
        Pass
        {
            Name "SnowFlowLine"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float4 positionOS : POSITION; half4 colour : COLOR; float4 track : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 colour : COLOR; float4 track : TEXCOORD0; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.colour = v.colour;
                o.track = v.track;
                return o;
            }

            // Chevrons: one every Period pixels, moving Speed pixels a second; Width the white stroke, Edge the dark one round it.
            static const float Period = 30, Speed = 22, Width = 1.25, Edge = 1.1;

            half4 Frag(Varyings i) : SV_Target
            {
                half4 c = i.colour;
                float mode = round(i.track.w);
                if (mode == 2)
                {
                    // 45-degree stripes on the screen, 3 px red, 3 px white (the legend swatch's hatching)
                    float s = frac((i.positionCS.x + i.positionCS.y) / 8.5);
                    if (s > 0.5) c.rgb = half3(1, 1, 1);
                    return c;
                }
                if (mode == 3)
                {
                    if (frac(i.track.x / 12) > 0.58) c.a = 0;
                    return c;
                }
                if (abs(mode) == 1 && i.track.z >= 2.5)
                {
                    float hw = i.track.z, across = abs(i.track.y) * hw;
                    float a = i.track.x * mode - _Time.y * Speed;
                    float s = a - floor(a / Period) * Period;
                    // A chevron pointing the way the water goes: its arms trail back as they go out from the middle.
                    float arm = min(hw * 0.72, 5.5);
                    float d = abs(s - (Period * 0.5 - across * 0.9));
                    if (across <= arm)
                    {
                        if (d < Width) c = half4(1, 1, 1, c.a);
                        else if (d < Width + Edge) c.rgb = lerp(c.rgb, half3(0.05, 0.09, 0.13), 0.85);
                    }
                }
                return c;
            }
            ENDHLSL
        }
    }
}
