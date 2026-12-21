Shader "MechJeb/DiffuseAmbient"
{
Properties {
	_Color ("Main Color", Color) = (1,1,1,1)
	_MainTex ("Base (RGB)", 2D) = "white" {}
	_SelfAmbiant("_SelfAmbiant", Range(0,1) ) = 0.5
}
SubShader {
	Tags { "RenderType"="Opaque" }
	LOD 200

CGPROGRAM
// MechJeb's debug arrows and spheres: lit by the main light only, no shadows (their renderers neither cast nor receive any),
// no lightmaps, forward rendering only. Each option left out is a set of shader variants not compiled for every graphics API.
#pragma surface surf Lambert noshadow noforwardadd nolightmap nodynlightmap nodirlightmap nometa exclude_path:deferred exclude_path:prepass

sampler2D _MainTex;
fixed4 _Color;
float _SelfAmbiant;

struct Input {
	float2 uv_MainTex; 
};

void surf (Input IN, inout SurfaceOutput o) {
	fixed4 c = tex2D(_MainTex, IN.uv_MainTex) * _Color;
	o.Albedo = c.rgb;
	o.Alpha = c.a;
	o.Emission = c.rgb * _SelfAmbiant;
}
ENDCG
}

Fallback "VertexLit"
}
