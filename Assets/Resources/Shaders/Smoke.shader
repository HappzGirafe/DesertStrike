// A smoke grenade's cloud (SmokeCloud): all its puffs are one mesh, drawn in one go. Each corner knows its puff's middle, so
// the puffs grow, breathe and turn here, not one by one in the game's code. The light is the sun's or moon's, the sky's and a
// little of the smoke's own; whether a puff is in the shade comes with the mesh, so no shadow map is read, and there are no
// passes for more lights (they only shine on it from corner to corner). Built-in pipeline, LDR, gamma colour space.
Shader "Hidden/Low Strike/Smoke"
{
    SubShader
    {
        // Before the map: whatever a cloud hides then costs nothing.
        Tags { "Queue" = "Geometry-10" "RenderType" = "Opaque" "IgnoreProjector" = "True" }

        Pass
        {
            Tags { "LightMode" = "ForwardBase" }

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_vertex _ VERTEXLIGHT_ON
            #include "UnityCG.cginc"
            #include "UnityLightingCommon.cginc"

            float4 _Cloud;   // x: how big the puffs are now (0 to 1), y: how old the cloud is (seconds)

            struct appdata
            {
                float4 vertex : POSITION;    // from the puff's middle, full size
                float3 normal : NORMAL;
                float4 puff : TEXCOORD0;     // the puff's middle (from the cloud's), and its number
                half4 color : COLOR;         // how grey it is; how much of the sun reaches it; which way it turns
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                half4 normal : TEXCOORD0;    // and how strongly the sun lights it
                half3 glow : TEXCOORD1;      // all the light but the sun's
                UNITY_FOG_COORDS(2)
            };

            v2f vert (appdata v)
            {
                float size = _Cloud.x * (1 + 0.035 * sin(_Cloud.y * 1.1 + v.puff.w * 1.7));
                float s, c;
                sincos(radians(v.color.b > 0.5 ? 7 : -5) * _Cloud.y, s, c);
                float3 corner = v.vertex.xyz * size;
                corner = float3(corner.x * c + corner.z * s, corner.y, corner.z * c - corner.x * s);
                half3 normal = half3(v.normal.x * c + v.normal.z * s, v.normal.y, v.normal.z * c - v.normal.x * s);
                float3 world = mul(unity_ObjectToWorld, float4(corner + v.puff.xyz, 1)).xyz;

                v2f o;
                o.pos = mul(UNITY_MATRIX_VP, float4(world, 1));
                half3 around = max(0, ShadeSH9(half4(normal, 1)));
                #ifdef VERTEXLIGHT_ON
                around += Shade4PointLights(unity_4LightPosX0, unity_4LightPosY0, unity_4LightPosZ0,
                                            unity_LightColor[0].rgb, unity_LightColor[1].rgb, unity_LightColor[2].rgb, unity_LightColor[3].rgb,
                                            unity_4LightAtten0, world, normal);
                #endif
                // As bright as the puffs were with the map's own material (fitted to pictures of 1.22.15).
                half grey = v.color.r, takes = 0.44 * grey + 0.125;
                o.glow = grey * half3(0.5, 0.5, 0.505) + around * takes;
                o.normal = half4(normal, v.color.g * takes);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            half4 frag (v2f i) : SV_Target
            {
                half sun = saturate(dot(normalize(i.normal.xyz), (half3)_WorldSpaceLightPos0.xyz)) * i.normal.w;
                half4 color = half4(i.glow + _LightColor0.rgb * sun, 1);
                UNITY_APPLY_FOG(i.fogCoord, color);
                return color;
            }
            ENDCG
        }
    }
    Fallback Off
}
