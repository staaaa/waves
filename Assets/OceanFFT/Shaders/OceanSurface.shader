Shader "OceanFFT/OceanSurface"
{
    Properties
    {
        [NoScaleOffset] _DisplacementMap ("Displacement Map", 2D) = "black" {}
        [NoScaleOffset] _NormalMap ("Normal Map", 2D) = "bump" {}

        _BaseColor ("Water Color", Color) = (0.305, 0.538, 0.726, 1)
        _ScatterColor ("Secondary Color", Color) = (0.16, 0.64, 0.58, 1)
        _TroughColor ("Trough Color", Color) = (0.012, 0.055, 0.11, 1)
        _FoamColor ("Foam Color", Color) = (0.93, 0.96, 0.97, 1)
        _FoamIntensity ("Foam Intensity", Range(0, 1)) = 0.85
        _FresnelStrength ("Fresnel Reflection Strength", Range(0, 1)) = 1
        _ScatterStrength ("Secondary Color Strength", Range(0, 2)) = 1
        _WireColor ("Wireframe Line Color", Color) = (0.25, 0.90, 1.0, 1)
        _WireBgColor ("Wireframe Base Color", Color) = (0.025, 0.075, 0.14, 1)

        _Smoothness ("Smoothness", Range(0, 1)) = 0.72
        _SpecularStrength ("Specular Strength", Range(0, 2)) = 0.45

        _PatchSize ("Patch Size L", Float) = 100
        _MeshResolution ("Mesh Resolution", Float) = 128
        _HeightVisRange ("Height Visualization Range", Float) = 4
        _DebugMode ("Debug Mode", Int) = 0
        _SplitSide ("A/B Split Side (0 off, 1 left, 2 right)", Float) = 0
        _SplitPosition ("A/B Split Position", Range(0, 1)) = 0.5
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_DisplacementMap);
        SAMPLER(sampler_DisplacementMap);

        TEXTURE2D(_NormalMap);
        SAMPLER(sampler_NormalMap);

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _ScatterColor;
            half4 _TroughColor;
            half4 _FoamColor;
            half _FoamIntensity;
            half _FresnelStrength;
            half _ScatterStrength;
            half4 _WireColor;
            half4 _WireBgColor;
            half _Smoothness;
            half _SpecularStrength;
            float _PatchSize;
            float _MeshResolution;
            float _HeightVisRange;
            int _DebugMode;
            float _SplitSide;
            float _SplitPosition;
        CBUFFER_END

        // A/B comparison: the same tiles are drawn with two materials, each keeping one side of the divider.
        void ApplySplitClip(float4 positionCS)
        {
            if (_SplitSide < 0.5)
                return;
            float sx = GetNormalizedScreenSpaceUV(positionCS).x;
            clip(_SplitSide < 1.5 ? (_SplitPosition - sx) : (sx - _SplitPosition));
        }

        struct OceanDisplacedVertex
        {
            float3 positionWS;
            float2 oceanUV;
            float waveHeight;
        };

        OceanDisplacedVertex DisplaceOceanVertex(float3 positionOS)
        {
            OceanDisplacedVertex o;
            float3 baseWS = TransformObjectToWorld(positionOS);
            float invPatch = 1.0 / max(_PatchSize, 0.001);
            o.oceanUV = baseWS.xz * invPatch;

            float3 disp = SAMPLE_TEXTURE2D_LOD(_DisplacementMap, sampler_DisplacementMap, o.oceanUV, 0).xyz;
            o.positionWS = baseWS + disp;
            o.waveHeight = disp.y;
            return o;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 oceanUV : TEXCOORD1;
                float2 meshGridUV : TEXCOORD2;
                float waveHeight : TEXCOORD3;
                float fogFactor : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                OceanDisplacedVertex disp = DisplaceOceanVertex(input.positionOS.xyz);

                output.positionWS = disp.positionWS;
                output.positionCS = TransformWorldToHClip(disp.positionWS);
                output.oceanUV = disp.oceanUV;
                output.meshGridUV = input.uv * _MeshResolution;
                output.waveHeight = disp.waveHeight;
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            // HDRI environment set globally by OceanEnvironment.
            // _OceanEnvParams: x = sky rotation (rad), y = exposure, z = 1 if _OceanEnvMap is valid.
            TEXTURECUBE(_OceanEnvMap);
            SAMPLER(sampler_OceanEnvMap);
            float4 _OceanEnvParams;

            half3 SampleOceanEnvironment(half3 reflectDir, half perceptualRoughness)
            {
                if (_OceanEnvParams.z < 0.5)
                    return GlossyEnvironmentReflection(reflectDir, perceptualRoughness, 1.0h);

                // Never reflect the empty lower hemisphere of a "puresky" HDRI.
                float3 dir = normalize(float3(reflectDir.x, max(reflectDir.y, 0.02), reflectDir.z));

                // Same rotation as Skybox/Cubemap's RotateAroundYInDegrees so reflections match the sky.
                float s, c;
                sincos(_OceanEnvParams.x, s, c);
                dir = float3(c * dir.x - s * dir.z, dir.y, s * dir.x + c * dir.z);

                half mip = PerceptualRoughnessToMipmapLevel(perceptualRoughness);
                return SAMPLE_TEXTURECUBE_LOD(_OceanEnvMap, sampler_OceanEnvMap, dir, mip).rgb * _OceanEnvParams.y;
            }

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1, 0));
                float c = Hash21(i + float2(0, 1));
                float d = Hash21(i + float2(1, 1));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            half3 DebugHueToRgb(float h)
            {
                return saturate(abs(frac(h + float3(0.0, 2.0 / 3.0, 1.0 / 3.0)) * 6.0 - 3.0) - 1.0);
            }

            half3 DebugDiverging(float v)
            {
                v = clamp(v, -1.0, 1.0);
                half3 mid = half3(0.92h, 0.92h, 0.92h);
                return v < 0.0 ? lerp(mid, half3(0.12h, 0.32h, 0.92h), -v) : lerp(mid, half3(0.92h, 0.25h, 0.12h), v);
            }

            // Same colormap as VisualizeTexture in OceanFFT.compute.
            half3 DebugJacobian(float j)
            {
                if (j < 0.0)
                    return half3(0.85h, 0.0h, 0.75h);                                                    // folded over itself
                if (j < 1.0)
                    return lerp(half3(1.0h, 0.35h, 0.05h), half3(0.95h, 0.95h, 0.95h), j);               // compressed
                return lerp(half3(0.95h, 0.95h, 0.95h), half3(0.15h, 0.4h, 0.95h), saturate(j - 1.0));  // stretched
            }

            // Modes 3..7: Height, Displacement, Jacobian, Foam, TileUV (OceanDebugViewMode).
            half3 DebugViewColor(float4 disp, float foam, float2 oceanUV)
            {
                float range = max(_HeightVisRange, 0.1);
                if (_DebugMode == 3)
                    return DebugDiverging(disp.y / range);
                if (_DebugMode == 4)
                {
                    float2 d = disp.xz / range;
                    half3 hue = DebugHueToRgb(atan2(d.y, d.x) / 6.28318530718 + 0.5);
                    return lerp(half3(0.5h, 0.5h, 0.5h), hue, saturate(length(d) * 1.5));
                }
                if (_DebugMode == 5)
                    return DebugJacobian(disp.w);
                if (_DebugMode == 6)
                    return lerp(half3(0.03h, 0.08h, 0.2h), half3(1.0h, 1.0h, 1.0h), saturate(foam));

                // Tile UV: one color ramp per FFT patch, white lines where the patch repeats.
                float2 f = frac(oceanUV);
                float2 edge = min(f, 1.0 - f) / max(fwidth(oceanUV), 1e-5);
                float tileLine = 1.0 - saturate(min(edge.x, edge.y) - 1.0);
                half3 c = half3(f.x, f.y, 0.35h);
                return lerp(c, half3(1.0h, 1.0h, 1.0h), tileLine);
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                ApplySplitClip(input.positionCS);

                float4 normalFoam = SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, input.oceanUV);
                float3 sampledNormal = normalFoam.xyz;
                half3 normalWS = normalize(half3(TransformObjectToWorldNormal(sampledNormal)));
                half3 viewDirWS = half3(GetWorldSpaceNormalizeViewDir(input.positionWS));

                if (_DebugMode == 2)
                {
                    half3 normColor = saturate(normalWS * 0.5h + 0.5h);
                    return half4(MixFog(normColor, input.fogFactor), 1.0h);
                }

                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                Light mainLight = GetMainLight(shadowCoord);

                half NdotL = saturate(dot(normalWS, mainLight.direction));
                half shadowAtten = mainLight.distanceAttenuation * mainLight.shadowAttenuation;

                if (_DebugMode >= 3)
                {
                    float4 dispSample = SAMPLE_TEXTURE2D(_DisplacementMap, sampler_DisplacementMap, input.oceanUV);
                    half3 dbg = DebugViewColor(dispSample, normalFoam.w, input.oceanUV);
                    // Mild lambert shading keeps the wave shape readable.
                    return half4(MixFog(dbg * (0.55h + 0.45h * NdotL), input.fogFactor), 1.0h);
                }

                float hFactor = saturate(input.waveHeight / max(_HeightVisRange, 0.1) * 0.5 + 0.5);
                half3 baseAlbedo = lerp(_TroughColor.rgb, _BaseColor.rgb, smoothstep(0.0, 0.65, hFactor));

                // Second shade: light scattering through thin crests, strongest when looking toward the light.
                half backLight = pow(saturate(dot(viewDirWS, -mainLight.direction) * 0.5h + 0.5h), 3.0h);
                half scatterMask = smoothstep(0.45, 1.0, hFactor) * (0.55h + 0.9h * backLight);
                baseAlbedo = lerp(baseAlbedo, _ScatterColor.rgb, saturate(scatterMask * _ScatterStrength));

                bool wire = _DebugMode == 1;
                if (wire)
                {
                    baseAlbedo = _WireBgColor.rgb;
                }

                half3 ambientLight = SampleSH(normalWS);
                half3 ambient = baseAlbedo * ambientLight;
                half3 diffuse = baseAlbedo * mainLight.color * (NdotL * shadowAtten);

                half3 halfVec = SafeNormalize(mainLight.direction + viewDirWS);
                half NdotH = saturate(dot(normalWS, halfVec));
                half specPower = exp2(10.0h * _Smoothness + 1.0h);
                half3 specular = mainLight.color * (pow(NdotH, specPower) * _SpecularStrength * shadowAtten * NdotL);

                // Schlick Fresnel (F0 = 0.02 for water) blending the water body toward the environment reflection.
                half NdotV = saturate(dot(normalWS, viewDirWS));
                half fresnel = 0.02h + 0.98h * pow(1.0h - NdotV, 5.0h);
                fresnel *= wire ? 0.0h : _FresnelStrength;
                half3 reflectDir = reflect(-viewDirWS, normalWS);
                half3 reflection = SampleOceanEnvironment(reflectDir, 1.0h - _Smoothness);

                half3 color = lerp(ambient + diffuse, reflection, fresnel) + specular;

                // Foam: Jacobian mask from the compute pass, broken up with world-space noise.
                if (!wire)
                {
                    float2 foamP = input.positionWS.xz;
                    float noise = ValueNoise(foamP * 0.45) * 0.6 + ValueNoise(foamP * 1.7) * 0.4;
                    float foamMask = normalFoam.w;
                    float foam = smoothstep(noise * 0.55, noise * 0.55 + 0.35, foamMask) * _FoamIntensity;
                    half3 foamLit = _FoamColor.rgb * (ambientLight + mainLight.color * (NdotL * 0.7h + 0.3h) * shadowAtten);
                    color = lerp(color, foamLit, foam);
                }

                if (_DebugMode == 1)
                {
                    float2 cellUV = input.meshGridUV;
                    float2 grid = abs(frac(cellUV - 0.5) - 0.5) / max(fwidth(cellUV), 1e-5);
                    float quadLine = 1.0 - saturate(min(grid.x, grid.y));

                    float diagCoord = cellUV.x + cellUV.y;
                    float diagDist = abs(frac(diagCoord - 0.5) - 0.5) / max(fwidth(diagCoord), 1e-5);
                    float diagLine = (1.0 - saturate(diagDist)) * 0.4;

                    float wireMask = saturate(max(quadLine, diagLine));
                    color = lerp(color, _WireColor.rgb, wireMask);
                }

                color = MixFog(color, input.fogFactor);
                return half4(color, 1.0h);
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
            #pragma target 4.5
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings ShadowVert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                OceanDisplacedVertex disp = DisplaceOceanVertex(input.positionOS.xyz);
                float3 sampledNormal = SAMPLE_TEXTURE2D_LOD(_NormalMap, sampler_NormalMap, disp.oceanUV, 0).xyz;
                float3 normalWS = normalize(TransformObjectToWorldNormal(sampledNormal));

            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDirWS = normalize(_LightPosition - disp.positionWS);
            #else
                float3 lightDirWS = _LightDirection;
            #endif

                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(disp.positionWS, normalWS, lightDirWS));
                output.positionCS = ApplyShadowClamping(positionCS);
                return output;
            }

            half4 ShadowFrag(Varyings input) : SV_Target
            {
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
            #pragma target 4.5
            #pragma vertex DepthVert
            #pragma fragment DepthFrag

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings DepthVert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                OceanDisplacedVertex disp = DisplaceOceanVertex(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(disp.positionWS);
                return output;
            }

            half DepthFrag(Varyings input) : SV_Target
            {
                ApplySplitClip(input.positionCS);
                return input.positionCS.z;
            }
            ENDHLSL
        }
    }
}
