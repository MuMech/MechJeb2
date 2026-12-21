Shader "MechJeb/DiffuseAmbientIgnoreZ"
{
Properties {
	_Color ("Main Color", Color) = (1,1,1,1)
	_MainTex ("Base (RGB)", 2D) = "white" {}
	_SelfAmbiant("_SelfAmbiant", Range(0,1) ) = 0.5
}
SubShader {
	Tags { 
	    "Queue"="Overlay"
	    "RenderType"="Opaque" 
	}
	// drawn over everything, after the transparent queue, and leaves the depth buffer as it was so nothing drawn later is hidden by it
	ZTest Always
	ZWrite Off

	LOD 200

CGPROGRAM
// as MJ_DiffuseAmbiant.shader: main light only, no shadows, no lightmaps, forward rendering only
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