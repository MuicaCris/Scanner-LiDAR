Shader "LiDAR/PointCloud"
{
    Properties
    {
        _PointSize ("Point Size", Float) = 0.04
        _Lifetime ("Lifetime", Float) = 12.0
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }

        Pass
        {
            Blend One One
            ZWrite Off
            Cull Off

            CGPROGRAM
            #pragma vertex vert
            #pragma geometry geom
            #pragma fragment frag
            #pragma target 4.5

            #include "UnityCG.cginc"

            struct PointData
            {
                float3 position;
                float birthTime;
                float3 normal;
                float padding;
            };

            StructuredBuffer<PointData> _PointCloud;

            float _PointSize;
            float _Lifetime;
            float _CurrentTime;

            struct v2g
            {
                float4 worldPosition : TEXCOORD0;
                float4 color : COLOR;
            };

            struct g2f
            {
                float4 position : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            v2g vert(uint id : SV_VertexID)
            {
                v2g o;

                PointData p = _PointCloud[id];

                float age = (_CurrentTime - p.birthTime) / _Lifetime;
                age = saturate(age);

                float alpha = pow(1.0 - age, 3.0);

                float3 youngColor = float3(0.85, 1.0, 1.0);
                float3 midColor   = float3(0.1, 0.6, 1.0);
                float3 oldColor   = float3(0.0, 0.1, 0.5);

                float3 color;
                if (age < 0.4)
                    color = lerp(youngColor, midColor, age / 0.4);
                else
                    color = lerp(midColor, oldColor, (age - 0.4) / 0.6);

                float upDot = saturate(dot(p.normal, float3(0, 1, 0)) * 0.5 + 0.5);
                color *= lerp(0.5, 1.0, upDot);

                o.worldPosition = float4(p.position, 1.0);

                o.color = float4(color * alpha, alpha);

                return o;
            }

            [maxvertexcount(4)]
            void geom(point v2g inputPoint[1], inout TriangleStream<g2f> stream)
            {
                if (inputPoint[0].color.a <= 0.002)
                    return;

                float3 cameraRight = UNITY_MATRIX_V[0].xyz;
                float3 cameraUp = UNITY_MATRIX_V[1].xyz;

                float halfSize = _PointSize / UNITY_MATRIX_P[1][1];

                float2 offsets[4] = { float2(-1,-1), float2(1,-1), float2(-1,1), float2(1,1) };

                g2f o;
                o.color = inputPoint[0].color;

                [unroll]
                for (int i = 0; i < 4; i++)
                {
                    float3 worldOffset = (cameraRight * offsets[i].x + cameraUp * offsets[i].y) * halfSize;
                    o.position = mul(UNITY_MATRIX_VP, inputPoint[0].worldPosition + float4(worldOffset, 0));
                    o.uv = offsets[i];
                    stream.Append(o);
                }
            }

            float4 frag(g2f i) : SV_Target
            {
                clip(i.color.a - 0.002);
                clip(1.0 - dot(i.uv, i.uv));
                return i.color;
            }

            ENDCG
        }
    }
}
