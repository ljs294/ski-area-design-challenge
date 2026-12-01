// Task 4.08 PR C-c: the cornices, curls of wind-packed snow hanging out over the drop on the best lee crests (WindLips.hlsl).
// Presentation/Cornices.cs sweeps one profile along each crest line; every vertex keeps its crest point (on the natural
// ground), the crest's outward direction and its place on the profile, and this vertex stage sizes the whole curl from the
// snow on the crest today: it grows through the winter, sags and thins while the snow melts, and is gone with it, with no
// mesh rebuilds. The top starts behind the break at the shell's own height (the shell's lift, its smoothing and the lip),
// so the lip rolls straight into the overhang. Lit as the shell's snow is (SnowLit); the underside in a cool shade.
Shader "MountainPlanner/Cornice"
{
    Properties
    {
        _Albedo ("Albedo + height (array)", 2DArray) = "" {}
        _SnowTile ("Snow metres per repeat", Float) = 12
    }
    SubShader
    {
        Tags { "Queue" = "Geometry" "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D_ARRAY(_Albedo); SAMPLER(sampler_Albedo);
        CBUFFER_START(UnityPerMaterial)
            float _SnowTile;
        CBUFFER_END
        static const int SnowLayer = 0;
        #include "Snow.hlsl"
        // SnowEdge.hlsl's smoothing reads the tile's heightmap; a cornice has none (its crest's box comes in its vertex).
        TEXTURE2D(_Heightmap);
        float4 _HeightmapParams;
        SAMPLER(sampler_mp_linear_clamp);
        #include "SnowEdge.hlsl"

        // The underside's cool shade, and how much of the sky it misses.
        static const float3 CorniceUnderTint = float3(0.42, 0.52, 0.80);
        static const float CorniceUnderSky = 0.5;
        // Spring: the nose droops this share of the thickness at its tip, and thins this share.
        static const float CorniceSagDrop = 0.6;
        static const float CorniceSagThin = 0.3;
        // The reach wanders along the crest (metres of crest per wave).
        static const float CorniceWaveLong = 17;
        static const float CorniceWaveShort = 6.5;

        struct Attributes
        {
            float4 positionOS : POSITION;   // the crest point, on the natural ground
            float3 normalOS : NORMAL;       // the crest's outward direction (x, z)
            float2 profile : TEXCOORD0;     // across (out, × reach) and up (× thickness), from the shell's top at the break
            float2 profileNormal : TEXCOORD1;
            float3 crest : TEXCOORD2;       // x: the earth box's mean less the point (the smoothing's fill), y: metres along, z: end taper
        };

        // Melting snow (corn, loose or wet granular, wet powder) on the crest: SnowEdgeGround's types.
        float CorniceMelting(float3 p)
        {
            int2 cell = clamp(int2(floor(SnowUV(p.xz) * _SnowDepthSize.xy)), int2(0, 0), int2(_SnowDepthSize.xy) - 1);
            int type = (int)round(LOAD_TEXTURE2D(_SnowSurfaceMap, cell).r * 255);
            return type == 6 || type == 8 || type == 9 || type == 10 ? 1 : 0;
        }

        // The vertex's world position and normal; under = 1 on the curl's underside.
        void CorniceVertex(Attributes v, out float3 positionWS, out float3 normalWS, out float under)
        {
            float3 anchor = TransformObjectToWorld(v.positionOS.xyz);
            float3 outward = normalize(float3(v.normalOS.x, 0, v.normalOS.z) + float3(1e-5, 0, 0));
            float lift = SnowLiftAt(anchor);
            float3 lip = WindLipAt(anchor.xz);
            float fill = _SnowEdgeParams.x > 0.5 ? clamp(v.crest.x, -lift, min(lift, FillMost)) * smoothstep(FillLeast, FillFull, lift) : 0;
            float drawn = max(0, lift + fill);
            // The lee's loaded snow sizes it (WindLipLoaded: the break itself is scoured).
            float load = max(drawn, max(SnowLift8At(anchor + outward * LoadNear), SnowLift8At(anchor + outward * LoadFar)));
            float top = anchor.y + drawn + WindLipFrom(float2(0, lip.y), load);
            float wave = 0.85 + 0.1 * sin(v.crest.y * (6.2832 / CorniceWaveLong)) + 0.05 * sin(v.crest.y * (6.2832 / CorniceWaveShort) + 1.3);
            float2 size = CorniceSize(load, lip.z) * float2(wave, 1) * v.crest.z;
            float sag = CorniceMelting(anchor);
            size.y *= 1 - CorniceSagThin * sag;
            float a = v.profile.x, b = v.profile.y - CorniceSagDrop * sag * saturate(a) * saturate(a);
            UNITY_BRANCH
            if (size.x < 0.05 || _LipParams.x < 0.5)
            {
                // No cornice here today: every vertex at one point, so its triangles draw nothing.
                positionWS = float3(anchor.x, top - 2, anchor.z);
                normalWS = float3(0, 1, 0);
                under = 0;
                return;
            }
            positionWS = float3(anchor.x, top, anchor.z) + outward * (a * size.x) + float3(0, b * size.y, 0);
            float2 pn = v.profileNormal / max(size, 0.05);
            normalWS = normalize(outward * pn.x + float3(0, pn.y, 0));
            under = smoothstep(0.1, -0.5, normalWS.y);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ WX_AIR WX_VEIL
            #pragma target 4.5
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Haze.hlsl"
            #include "FarShadow.hlsl"
            #include "InfoLayers.hlsl"
            #include "SnowLighting.hlsl"

            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float under : TEXCOORD2; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                CorniceVertex(v, o.positionWS, o.normalWS, o.under);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                return o;
            }

            half4 Frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                clip(0.5 - _MP_InfoView);   // the info layers paint the shell under it
                float3 p = i.positionWS;
                float3 n = normalize(i.normalWS) * (front ? 1 : -1);
                float3 view = normalize(GetWorldSpaceViewDir(p));
                if (dot(n, view) < 0) n = -n;
                SnowSurface look = SnowSurfaceAt(p);
                float3 albedo = SAMPLE_TEXTURE2D_ARRAY(_Albedo, sampler_Albedo, p.xz / _SnowTile, SnowLayer).rgb * look.tint;
                Light sun = MainLightWithFarShadow(p);
                float eyeDist = distance(p, _WorldSpaceCameraPos);
                float sky = TerrainSkyVisibility(p) * (1 - CorniceUnderSky * i.under);
                SnowLitInput s;
                s.albedo = albedo;
                s.normalDetail = n;
                s.normalSmooth = n;
                s.view = view;
                s.sunDir = sun.direction;
                s.sunLight = sun.color * sun.shadowAttenuation;
                s.sunCrease = 1;
                s.sunDisc = 1 - smoothstep(0.5, 0.9, _WxCloud.x) * saturate(_WxParams.x);
                s.ambient = SampleSH(n) * sky;
                s.skyLight = SampleSH(float3(0, 1, 0));
                s.skyVis = sky;
                s.positionWS = p;
                s.dist = eyeDist;
                s.px = eyeDist * 0.0012;
                s.shineFade = 1;
                float3 shine, twinkle;
                float3 lit = SnowLit(look, s, shine, twinkle);
                lit *= lerp(1, CorniceUnderTint, i.under);
                return half4(ApplyHaze(lit, p), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float4 Vert(Attributes v) : SV_POSITION
            {
                float3 p, n;
                float under;
                CorniceVertex(v, p, n, under);
                float4 cs = TransformWorldToHClip(ApplyShadowBias(p, n, _LightDirection));
                #if UNITY_REVERSED_Z
                    cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return cs;
            }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            float4 Vert(Attributes v) : SV_POSITION
            {
                float3 p, n;
                float under;
                CorniceVertex(v, p, n, under);
                return TransformWorldToHClip(p);
            }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
