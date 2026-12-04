Shader "Hidden/Game/BodycamLens"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off Cull Off ZTest Always

        Pass
        {
            Name "BodycamLens"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float _Fisheye;        // 0..1.3 (radians at the frame corner)
            float _Chromatic;      // 0..0.03
            float _Vignette;       // 0..1
            float _VignetteRadius; // where the lens barrel starts, in half-diagonals
            float _Falloff;        // natural cos^4 falloff amount
            float _Grain;          // 0..0.2
            float _Compression;    // 0..1 chroma subsampling + banding
            float _Sharpen;        // 0..1.5
            float _Saturation;     // 1 = untouched
            float _Split;          // x < _Split shows the raw image
            float _NoiseTime;
            float4 _EdgeTint;      // lens barrel fringe colour

            float Hash12(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            // Corner-normalised lens space: |d| == 1 at the frame corner.
            float2 ToLens(float2 uv, float aspect)
            {
                float2 d = (uv - 0.5) * 2.0;
                d.x *= aspect;
                return d / sqrt(1.0 + aspect * aspect);
            }

            float2 FromLens(float2 d, float aspect)
            {
                d *= sqrt(1.0 + aspect * aspect);
                d.x /= aspect;
                return d * 0.5 + 0.5;
            }

            // Equidistant fisheye resampled from the rectilinear render.
            float2 Distort(float2 d, float k)
            {
                float r = length(d);
                if (k < 1e-3 || r < 1e-5) return d;
                float s = tan(r * k) / (tan(k) * r);
                return d * s;
            }

            float3 Fetch(float2 uv)
            {
                return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0).rgb;
            }

            float3 ToYCbCr(float3 c)
            {
                float y = dot(c, float3(0.299, 0.587, 0.114));
                return float3(y, (c.b - y) * 0.564, (c.r - y) * 0.713);
            }

            float3 FromYCbCr(float3 c)
            {
                float r = c.x + 1.403 * c.z;
                float b = c.x + 1.773 * c.y;
                float g = (c.x - 0.299 * r - 0.114 * b) / 0.587;
                return float3(r, g, b);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float3 raw = Fetch(uv);
                if (uv.x < _Split)
                {
                    float seam = step(_Split - 1.5 * _BlitTexture_TexelSize.x, uv.x);
                    return half4(lerp(raw, float3(1, 1, 1), seam), 1);
                }

                float aspect = _BlitTexture_TexelSize.z / _BlitTexture_TexelSize.w;
                float2 d = ToLens(uv, aspect);
                float r = length(d);

                // Fisheye + lateral chromatic aberration (per-channel focal length).
                float ca = _Chromatic * r * r;
                float2 uvR = FromLens(Distort(d, _Fisheye) * (1.0 + ca), aspect);
                float2 uvG = FromLens(Distort(d, _Fisheye), aspect);
                float2 uvB = FromLens(Distort(d, _Fisheye) * (1.0 - ca), aspect);
                #if defined(SHADER_API_MOBILE)
                float3 col = Fetch(uvG);
#else
                float3 col = float3(Fetch(uvR).r, Fetch(uvG).g, Fetch(uvB).b);
#endif

                // In-camera sharpening: cheap unsharp mask, gives the haloed "action cam" edges.
                #if !defined(SHADER_API_MOBILE)
                float2 px = _BlitTexture_TexelSize.xy * 1.25;
                float3 blur = (Fetch(uvG + float2(px.x, 0)) + Fetch(uvG - float2(px.x, 0)) +
                               Fetch(uvG + float2(0, px.y)) + Fetch(uvG - float2(0, px.y))) * 0.25;
                col += (col - blur) * _Sharpen;
#endif

                // Codec: chroma carried at a quarter of the resolution, luma banded in the shadows.
                #if defined(SHADER_API_MOBILE)
                if (false)
#else
                if (_Compression > 0.001)
#endif
                {
                    float2 block = _BlitTexture_TexelSize.xy * 8.0;
                    float2 uvBlock = (floor(uvG / block) + 0.5) * block;
                    float3 lo = ToYCbCr(Fetch(uvBlock));
                    float3 hi = ToYCbCr(col);
                    hi.yz = lerp(hi.yz, lo.yz, saturate(_Compression));
                    float bands = lerp(256.0, 48.0, saturate(_Compression));
                    float shadow = 1.0 - smoothstep(0.0, 0.25, hi.x);
                    hi.x = lerp(hi.x, lerp(hi.x, lo.x, 0.35), shadow * _Compression);
                    hi.x = lerp(hi.x, floor(hi.x * bands + 0.5) / bands, shadow);
                    col = FromYCbCr(hi);
                }

                // Sensor noise: stronger where the signal is weak, slightly coloured.
                float2 seed = uv * _BlitTexture_TexelSize.zw + _NoiseTime * float2(37.0, 91.0);
                float3 n = float3(Hash12(seed), Hash12(seed + 17.3), Hash12(seed + 41.7)) - 0.5;
                float luma = dot(col, float3(0.2126, 0.7152, 0.0722));
                float nAmp = _Grain * lerp(1.0, 0.25, saturate(luma * 1.5));
                col += lerp(n.ggg, n, 0.35) * nAmp;

                luma = dot(col, float3(0.2126, 0.7152, 0.0722));
                col = lerp(luma.xxx, col, _Saturation);

                // Optical falloff + the physical edge of the lens barrel.
                float theta = r * max(_Fisheye, 0.35);
                float c4 = pow(saturate(cos(theta)), 4.0);
                col *= lerp(1.0, c4, _Falloff);

                float edge = smoothstep(_VignetteRadius - 0.16, _VignetteRadius + 0.05, r);
                float fringe = smoothstep(_VignetteRadius - 0.22, _VignetteRadius - 0.05, r) * (1.0 - edge);
                col += _EdgeTint.rgb * fringe * _Vignette * 0.35 * (0.3 + luma);
                col *= 1.0 - edge * _Vignette;

                return half4(max(col, 0.0), 1.0);
            }
            ENDHLSL
        }
    }
}
