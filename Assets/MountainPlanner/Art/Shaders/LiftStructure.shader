// The lift assets' shader (decisions LP2, LP5, LP6; tools/assets/lifts/README.md): physically based URP
// lighting over a shared palette, with the model's own data doing the rest.
//   UV2 (palette)  one swatch per face: RGB albedo, A packs metallic (A >= 0.5) and smoothness ((A mod 0.5) * 2)
//   UV0 (detail)   box-mapped metres + atlas tile (SampleDetail): RG tangent-space normal, B cavity, A brightness (0.5 = neutral)
//   UV1 (data)     x = snow capacity, y = livery mask: 1 takes _LiveryColor (the primary, the drive hood), 2 _AccentColor (LT41)
//   colour R       baked ambient occlusion
// Snow settles on up-facing surfaces (the tree formula), scaled by capacity and _SnowLoad. Glass is the same
// shader with _LIFT_GLASS: premultiplied alpha (only its diffuse fades, its reflection stays whole) with a Fresnel
// opacity from _GlassAlpha face-on (coated station glass, 0.75) to 0.97 at grazing angles, no shadows or depth, so the interior shows through dark
// mirror glass (lift models 2, round 3: straight alpha scaled the reflection too and turned glass into a dull tint).
// Buildings (task 4.50 slice 3) use livery masks 3 (a lamp's lens) and 4 (window glass): at night they glow by
// _LampGlow and _WindowGlow (the material's lit or dark copy, LiftMaterials): the lenses by the global _BuildingNight
// (the night's weight), the windows by _BuildingDim (the failing light, BuildingGlow.Dim), each with the post exposure
// taken back out (MountainViewer.Lights). Lifts never paint 3 or 4, and both default 0. Every surface, lift or
// building, also takes the building lamps' light at night (LampLight.hlsl, part 2).
// A groomer (task 4.33 build 4) paints two more: 5, a lens that glows in its own swatch's colour (its work lamps white,
// its tail lamps red), and 6, the same, flashing (its amber beacons); neither takes the livery or the accent, and both
// glow by _LampGlow and _BuildingNight as a building's lenses do. Its tracks roll with _TRACK_ROLL (the LiftTrack
// material only): UV3 is each grouser bar vertex's slide (along the machine, up; metres) and UV4.x its turn (radians) to
// its place one bar on round the track, and _TrackRoll (per renderer, in bars) is how far along that it stands.
Shader "MountainPlanner/LiftStructure"
{
    Properties
    {
        [NoScaleOffset] _PaletteMap ("Palette (point sampled)", 2D) = "grey" {}
        [NoScaleOffset] _DetailMap ("Detail (RG normal, B cavity, A brightness)", 2D) = "linearGrey" {}
        _DetailStrength ("Detail strength", Range(0, 1)) = 1
        _DetailDensity ("Detail tiles per metre", Float) = 1
        _AOStrength ("Baked AO strength", Range(0, 1)) = 1
        _LiveryColor ("Livery colour", Color) = (0.72, 0.12, 0.09, 1)
        _AccentColor ("Accent colour", Color) = (0.13, 0.14, 0.15, 1)
        _SnowLoad ("Snow load", Range(0, 1)) = 1
        _SnowColor ("Snow colour", Color) = (0.93, 0.95, 0.98, 1)
        _SnowSmoothness ("Snow smoothness", Range(0, 1)) = 0.3
        _GlassAlpha ("Glass opacity face-on", Range(0, 1)) = 0.75
        [Toggle(_LIFT_GLASS)] _Glass ("Glass", Float) = 0
        [HideInInspector] _SrcBlend ("Src blend", Float) = 1
        [HideInInspector] _DstBlend ("Dst blend", Float) = 0
        [HideInInspector] _ZWrite ("Z write", Float) = 1
        _LampGlow ("Lamp lens glow (mask 3)", Float) = 0
        _WindowGlow ("Window glow (mask 4)", Float) = 0
        _TrackRoll ("Track roll, in bars (_TRACK_ROLL)", Float) = 0
        _LensBeat ("Beacon beat, 0 to 1 (per machine)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "AlphaTest+40" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float _DetailStrength;
            float _DetailDensity;
            float _AOStrength;
            float4 _LiveryColor;
            float _SnowLoad;
            float4 _SnowColor;
            float _SnowSmoothness;
            float _GlassAlpha;
            float _Glass;
            float4 _DetailMap_TexelSize;
            // New properties go after the existing ones (BB7): _AccentColor between _LiveryColor and _SnowLoad made the
            // bundled D3D12 runtime (Agility SDK 1.618) crash in Unity's device teardown on quit after a lifts benchmark.
            float4 _AccentColor;
            float _LampGlow;     // task 4.50 slice 3, after _AccentColor (BB7)
            float _WindowGlow;
            float _TrackRoll;    // task 4.33 build 4 (BB7); set per track by a property block (Snowcat)
            float _LensBeat;     // task 4.33 Gate 4, last (BB7): a machine's beacon beat, by a property block (Snowcat)
        CBUFFER_END
        float _BuildingNight;    // globals (task 4.50 slice 3): the night's weight and the failing light, each over exp2(exposure)
        float _BuildingDim;
        float _BeaconGlow;       // task 4.33 Gate 4: a working machine's beacon lenses, by day as well (GroomerLights)

        // Task 4.33 build 4: a track's grouser bars. Each bar moves toward the next bar's place by the fraction of
        // _TrackRoll, so at a whole number the track looks as it does at rest and the roll never shows a seam. The model's
        // frame: +Z along the machine, +Y up, the bars' axles along X.
        #if defined(_TRACK_ROLL)
            #define TRACK_ROLL_INPUTS float2 roll : TEXCOORD3; float2 rollTurn : TEXCOORD4;
            void TrackRoll(float2 slide, float turn, inout float3 positionOS, inout float3 normalOS)
            {
                float t = frac(_TrackRoll);
                positionOS.zy += slide * t;
                float s, c;
                sincos(turn * t, s, c);
                normalOS.zy = float2(normalOS.z * c - normalOS.y * s, normalOS.z * s + normalOS.y * c);
            }
        #else
            #define TRACK_ROLL_INPUTS
        #endif
        TEXTURE2D(_PaletteMap);   // sampled with the core library's sampler_PointClamp: flat swatches, no bleeding
        TEXTURE2D(_DetailMap); SAMPLER(sampler_DetailMap);

        // UV0 is box-mapped metres with the detail-atlas tile in the integer part of U (tile * 256 + metres; see
        // tools/assets/lifts/liftkit/textures.py). Sample inside that tile's 4 x 4 atlas cell, repeating every
        // metre, with the gradients of the unwrapped coordinates so mips don't jump at the wrap.
        // Task 07 (finding #10): sampling with the raw gradients let anisotropic filtering, at grazing angles, reach
        // across into the neighbouring atlas cells (grating, tread plate) and smear them over plain steel. Now the
        // detail is sampled isotropically at the major axis's mip, kept half a texel inside its own cell, and faded to
        // neutral (0.5: a flat normal, no cavity, unchanged brightness) as it shrinks below a few pixels of its cell.
        half4 SampleDetail(float2 uv0)
        {
            float tile = floor(uv0.x / 256.0);
            float2 local = float2(uv0.x - tile * 256.0, uv0.y) * _DetailDensity;
            float2 cell = float2(tile - 4.0 * floor(tile / 4.0), floor(tile / 4.0));
            float cellTexels = max(_DetailMap_TexelSize.z * 0.25, 1.0);
            float rho = max(length(ddx(local)), length(ddy(local))) * cellTexels;   // texels per pixel, major axis
            float lod = log2(max(rho, 1e-4));
            float maxLod = log2(cellTexels) - 2.0;                                   // the cell still 4 texels across
            float useLod = clamp(lod, 0.0, maxLod);
            float inset = 0.5 * exp2(useLod) / cellTexels;                          // half a texel at that mip
            float2 inCell = clamp(frac(local), inset, 1.0 - inset);
            half4 detail = SAMPLE_TEXTURE2D_LOD(_DetailMap, sampler_DetailMap, (cell + inCell) * 0.25, useLod);
            half fade = (half)saturate((lod - (maxLod - 1.5)) / 1.5);
            return lerp(detail, half4(0.5h, 0.5h, 0.5h, 0.5h), fade);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Stencil { Ref 8 WriteMask 8 Comp Always Pass Replace }   // task 4.06: the weather's screen pass leaves these pixels alone (WeatherVolume)
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ WX_AIR WX_KEEP   // task 4.06: the weather's fog while something's in the air; WX_KEEP while the screen pass draws the air and skips this (WeatherView)
            #pragma multi_compile_fragment _ GROOMER_LAMPS   // task 4.33 Gate 4: the groomers' lamps, only while a machine is lit (GroomerLights); off, the code is as it was before them
            #pragma shader_feature_local_fragment _LIFT_GLASS
            #pragma shader_feature_local_vertex _TRACK_ROLL
            #if defined(_LIFT_GLASS)
                // URP scales only the diffuse by alpha (blend One, OneMinusSrcAlpha). The 1 matters: URP tests it with
                // #if, and an empty define failed every glass variant, so the game drew all glass opaque until 2026-11-05.
                #define _ALPHAPREMULTIPLY_ON 1
            #endif
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
            #include "Weather.hlsl"
            #include "LampLight.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv0 : TEXCOORD0;
                float2 data : TEXCOORD1;
                float2 palette : TEXCOORD2;
                float4 color : COLOR;
                TRACK_ROLL_INPUTS
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv0 : TEXCOORD0;
                float2 data : TEXCOORD1;
                float2 palette : TEXCOORD2;
                float3 positionWS : TEXCOORD3;
                float3 normalWS : TEXCOORD4;
                float4 tangentWS : TEXCOORD5;
                half ao : TEXCOORD6;
                half fogFactor : TEXCOORD7;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                #if defined(_TRACK_ROLL)
                    TrackRoll(v.roll, v.rollTurn.x, v.positionOS.xyz, v.normalOS);
                    float3 unused = 0;
                    TrackRoll(0, v.rollTurn.x, unused, v.tangentOS.xyz);
                #endif
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                VertexNormalInputs n = GetVertexNormalInputs(v.normalOS, v.tangentOS);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = n.normalWS;
                o.tangentWS = float4(n.tangentWS, v.tangentOS.w * GetOddNegativeScale());
                o.uv0 = v.uv0;
                o.data = v.data;
                o.palette = v.palette;
                o.ao = v.color.r;
                o.fogFactor = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            // Task 4.50 slice 3 round 2 (owner 2026-11-26: flat, identical window cards don't look natural): how brightly a
            // lit window shows here, about 0.55-1.25. A slow wander through the world (1.7 m), so no two windows match and
            // none is one flat card; and the room seen through the glass: its bright ceiling from below or level, its
            // darker floor from above.
            float WindowHash(float3 c) { return frac(sin(dot(c, float3(127.1, 311.7, 74.7))) * 43758.5453); }
            half WindowLook(float3 positionWS, half3 viewDirWS)
            {
                float3 q = positionWS / 1.7, c = floor(q), f = q - c;
                f = f * f * (3.0 - 2.0 * f);
                float n = lerp(lerp(lerp(WindowHash(c), WindowHash(c + float3(1, 0, 0)), f.x),
                                    lerp(WindowHash(c + float3(0, 1, 0)), WindowHash(c + float3(1, 1, 0)), f.x), f.y),
                               lerp(lerp(WindowHash(c + float3(0, 0, 1)), WindowHash(c + float3(1, 0, 1)), f.x),
                                    lerp(WindowHash(c + float3(0, 1, 1)), WindowHash(c + float3(1, 1, 1)), f.x), f.y), f.z);
                half room = lerp(1.0h, 0.7h, saturate(viewDirWS.y * 1.6h));
                return (half)lerp(0.75, 1.25, n) * room;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                #if defined(LOD_FADE_CROSSFADE)
                    LODFadeCrossFade(i.positionCS);
                #endif
                half4 pal = SAMPLE_TEXTURE2D(_PaletteMap, sampler_PointClamp, i.palette);
                half metallic = pal.a >= 0.5h ? 1.0h : 0.0h;
                half smoothness = saturate((pal.a - 0.5h * metallic) * 2.0h);
                half4 detail = SampleDetail(i.uv0);
                half3 normalTS = normalize(half3((detail.rg * 2.0h - 1.0h) * _DetailStrength, 1.0h));
                half cavity = lerp(1.0h, saturate(detail.b * 2.0h), _DetailStrength);
                half3 albedo = pal.rgb * lerp(1.0h, detail.a * 2.0h, _DetailStrength);
                // The lift's two colours (LT41): a livery mask of 1 takes the primary, 2 the accent (parts painted 2 by the
                // model pipeline; until then every livery part is primary).
                half3 tint = lerp(half3(1.0h, 1.0h, 1.0h), (half3)_LiveryColor.rgb, saturate(i.data.y));
                tint = lerp(tint, (half3)_AccentColor.rgb, saturate(i.data.y - 1.0h));
                half ownLens = step(4.5h, (half)i.data.y);   // task 4.33 build 4: marks 5 and 6 keep their swatch's colour
                tint = lerp(tint, half3(1.0h, 1.0h, 1.0h), ownLens);
                albedo *= tint;

                float3 geometricN = normalize(i.normalWS);
                half snow = saturate(i.data.x * _SnowLoad * smoothstep(0.3, 0.8, geometricN.y));
                albedo = lerp(albedo, _SnowColor.rgb, snow);
                metallic *= 1.0h - snow;
                smoothness = lerp(smoothness, _SnowSmoothness, snow);
                normalTS = normalize(lerp(normalTS, half3(0, 0, 1), snow));

                float sgn = i.tangentWS.w;
                float3 bitangent = sgn * cross(geometricN, i.tangentWS.xyz);
                half3x3 tangentToWorld = half3x3(i.tangentWS.xyz, bitangent, geometricN);

                InputData input = (InputData)0;
                input.positionWS = i.positionWS;
                input.positionCS = i.positionCS;
                input.normalWS = NormalizeNormalPerPixel(TransformTangentToWorld(normalTS, tangentToWorld));
                input.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                input.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                input.fogCoord = i.fogFactor;
                input.bakedGI = SampleSH(input.normalWS);
                input.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                input.shadowMask = half4(1, 1, 1, 1);

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = albedo;
                surface.metallic = metallic;
                surface.smoothness = smoothness;
                surface.normalTS = normalTS;
                surface.occlusion = lerp(1.0h, i.ao, _AOStrength) * cavity;
                surface.alpha = 1.0h;
                #if defined(_LIFT_GLASS)
                    half facing = 1.0h - saturate(dot(input.normalWS, input.viewDirectionWS));
                    half glassAlpha = lerp((half)_GlassAlpha, 0.97h, facing * facing * facing * facing);
                    surface.alpha = glassAlpha;
                #endif

                half4 color = UniversalFragmentPBR(input, surface);
                // Task 4.50 slice 3 part 2: the building lamps' light (LampLight.hlsl), diffuse only (metal takes a little)
                color.rgb += albedo * lerp(1.0h, 0.35h, metallic) * surface.occlusion * (half3)LampLight(i.positionWS, input.normalWS);
                // Task 4.50 slice 3: a building's lenses (4000 K) and windows (3000 K, a soft warm white) at night.
                half lens = step(2.5h, (half)i.data.y) * (1.0h - step(3.5h, (half)i.data.y));
                half pane = step(3.5h, (half)i.data.y) * (1.0h - ownLens);
                color.rgb += lens * (half)(_LampGlow * _BuildingNight) * half3(1.0h, 0.64h, 0.37h);
                // Task 4.33 build 4: a groomer's lenses in their own colour. Mark 6 (a beacon) flashes twice a second on
                // its machine's beat (Gate 4: BeaconFlash, the same flash its light on the snow makes), by day as well
                // (_BeaconGlow, GroomerLights).
                half beacon = step(5.5h, (half)i.data.y);
                half flash = lerp(1.0h, (half)BeaconFlash(_LensBeat), beacon);
                half glowNight = lerp((half)_BuildingNight, max((half)_BuildingNight, (half)_BeaconGlow), beacon);
                color.rgb += ownLens * flash * (half)_LampGlow * glowNight * pal.rgb;
                UNITY_BRANCH
                if (pane * _WindowGlow * _BuildingDim > 0.001)
                    color.rgb += pane * (half)(_WindowGlow * _BuildingDim) * WindowLook(i.positionWS, input.viewDirectionWS) * half3(1.0h, 0.60h, 0.31h);
                color.rgb = MixFog(color.rgb, input.fogCoord);
                color.rgb = WeatherFogKeep(color.rgb, i.positionWS, 0.25h);   // task 4.06: the weather, silhouette kept
                #if defined(_LIFT_GLASS)
                    color.a = glassAlpha;
                #else
                    color.a = 1.0h;
                #endif
                return color;
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma shader_feature_local_vertex _TRACK_ROLL
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; TRACK_ROLL_INPUTS UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                #if defined(_TRACK_ROLL)
                    TrackRoll(v.roll, v.rollTurn.x, v.positionOS.xyz, v.normalOS);
                #endif
                float3 positionWS = TransformObjectToWorld(v.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(v.normalOS);
                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                    float3 lightDirection = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirection = _LightDirection;
                #endif
                float4 cs = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirection));
                #if UNITY_REVERSED_Z
                    cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                o.positionCS = cs;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                #if defined(LOD_FADE_CROSSFADE)
                    LODFadeCrossFade(i.positionCS);
                #endif
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma shader_feature_local_vertex _TRACK_ROLL
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"

            struct Attributes { float4 positionOS : POSITION; TRACK_ROLL_INPUTS UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                #if defined(_TRACK_ROLL)
                    float3 unused = 0;
                    TrackRoll(v.roll, v.rollTurn.x, v.positionOS.xyz, unused);
                #endif
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                return o;
            }

            half Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                #if defined(LOD_FADE_CROSSFADE)
                    LODFadeCrossFade(i.positionCS);
                #endif
                return i.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma shader_feature_local_vertex _TRACK_ROLL
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; TRACK_ROLL_INPUTS UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                #if defined(_TRACK_ROLL)
                    TrackRoll(v.roll, v.rollTurn.x, v.positionOS.xyz, v.normalOS);
                #endif
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }

            void Frag(Varyings i, out half4 outNormalWS : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(i);
                #if defined(LOD_FADE_CROSSFADE)
                    LODFadeCrossFade(i.positionCS);
                #endif
                outNormalWS = half4(NormalizeNormalPerPixel(i.normalWS), 0.0);
                #ifdef _WRITE_RENDERING_LAYERS
                    outRenderingLayers = EncodeMeshRenderingLayer();
                #endif
            }
            ENDHLSL
        }
    }
}
