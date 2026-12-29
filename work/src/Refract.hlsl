sampler2D surface : register(s0);
sampler2D slope : register(s1);
float2 amplitude : register(c0);

float4 main(float2 uv : TEXCOORD0) : COLOR0 {
    float2 normal = tex2D(slope, uv).rg * 2.0 - 1.0;
    float2 d = amplitude * normal;
    float4 centre = tex2D(surface, uv + d);
    float4 nearRay = tex2D(surface, uv + d * 0.84);
    float4 farRay = tex2D(surface, uv + d * 1.16);
    return float4(nearRay.r, centre.g, farRay.b, max(centre.a,max(nearRay.a,farRay.a)));
}
