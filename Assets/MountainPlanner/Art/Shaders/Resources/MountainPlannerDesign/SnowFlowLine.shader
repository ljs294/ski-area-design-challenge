// Bug Bash 2 BB123 part 2: the snowmaking maps' lines (Analysis > Snowmaking). NetworkLine's mesh rules (one mesh, coloured
// per vertex, drawn over the ground in the mesh's own order, never cut by a ridge), plus patterns worked out here so the mesh
// is never rebuilt for them: each vertex carries (distance along its line in metres, side -1..1, half width in pixels,
// pattern). Pattern 0 plain; +1 / -1 white chevrons with a dark edge moving along / against the line (the way the water
// flows); 2 red and white diagonal hatching (over the pipe limit); 3 dashes (no water reaches); 4 a hose's dashes (4 px on,
// 3 off); 5 a gun patch's dotted edge (2 on, 3 off).
// BB137 (snowmaking drawing is slow): the mesh is laid out once per change, in metres on the ground; this vertex stage
// keeps every size in screen pixels as the camera moves. TEXCOORD1 is the shape (a line end's other end and side; a
// corner's offset in pixels), TEXCOORD2 how to place it (kind: 0 fixed, 1 line end, 2 facing the camera, 3 lying on the
// ground; the sight-test site whose answer in _Seen hides it, -1 none; half width in pixels). _RefPx is metres a pixel
// where the camera looks, the patterns' scale.
Shader "MountainPlanner/SnowFlowLine"
{
    Properties
    {
        [NoScaleOffset] _Seen ("Sight answers (set by the game)", 2D) = "white" {}
        _RefPx ("Metres a pixel (set by the game)", Float) = 1
    }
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
            struct Attributes { float4 positionOS : POSITION; half4 colour : COLOR; float4 track : TEXCOORD0; float4 shape : TEXCOORD1; float4 how : TEXCOORD2; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 colour : COLOR; float4 track : TEXCOORD0; };

            TEXTURE2D(_Seen);
            float _RefPx;

            // Metres a pixel at a point: the same rule the mesh used to be laid out by on the CPU.
            float PxAt(float3 ws)
            {
                float perPixel = 2.0 / (UNITY_MATRIX_P[1][1] * _ScreenParams.y);
                return perPixel * distance(_WorldSpaceCameraPos, ws);
            }

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 at = TransformObjectToWorld(v.positionOS.xyz);
                float kind = round(v.how.x);
                if (kind == 1)
                {
                    // A line's end: pushed sideways across the stretch as the camera sees it, half its width in pixels
                    // measured at the stretch's middle (both ends alike, as before).
                    float3 other = TransformObjectToWorld(v.shape.xyz);
                    float3 mid = (at + other) * 0.5;
                    float3 side = cross(other - at, _WorldSpaceCameraPos - mid);
                    float m = length(side);
                    if (m > 1e-6) at += side / m * (v.shape.w * v.how.z * PxAt(mid));
                }
                else if (kind == 2)
                {
                    // A corner of a mark facing the camera: its offset in pixels along the camera's right and up.
                    float3 right = UNITY_MATRIX_V[0].xyz, up = UNITY_MATRIX_V[1].xyz;
                    at += (right * v.shape.x + up * v.shape.y) * PxAt(at);
                }
                else if (kind == 3)
                {
                    // A corner of a shape lying on the ground: its offset in pixels on the ground.
                    at += TransformObjectToWorldDir(float3(v.shape.x, 0, v.shape.z), false) * PxAt(at);
                }
                o.positionCS = TransformWorldToHClip(at);
                o.colour = v.colour;
                // Behind the ground: the site's answer (a stretch with one end hidden fades out along it, as before).
                int site = (int)round(v.how.y);
                if (site >= 0) o.colour.a *= LOAD_TEXTURE2D_LOD(_Seen, int2(site % 1024, site / 1024), 0).r;
                o.track = v.track;
                o.track.x = v.track.x / max(_RefPx, 1e-4);   // along: metres to pixels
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
                if (mode == 4)
                {
                    if (frac(i.track.x / 7) > 4.0 / 7) c.a = 0;
                    return c;
                }
                if (mode == 5)
                {
                    if (frac(i.track.x / 5) > 2.0 / 5) c.a = 0;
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
