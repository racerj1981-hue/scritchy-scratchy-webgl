Shader "UI/SceneTransition"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (0,0,0,1)
        _Progress ("Progress", Float) = 0
        _Rows ("Rows", Float) = 15
        _Cols ("Cols", Float) = 15
        _GridCount ("Grid Count", Float) = 25
        _GridSize ("Grid Size", Float) = 0.1
        _Softness ("Softness", Float) = 0.02
        _CascadeFactor ("Cascade Factor", Float) = 500
        _Direction ("Direction", Float) = 0
        _InvertDirection ("Invert Direction", Float) = 0
        _Scale ("Scale", Float) = 1
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="True" }
        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct appdata_t
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 texcoord : TEXCOORD0;
                float4 worldPosition : TEXCOORD1;
            };

            fixed4 _Color;
            float _Progress;
            float _Rows;
            float _Cols;
            float _GridCount;
            float _GridSize;
            float _Softness;
            float _CascadeFactor;
            float _Direction;
            float _InvertDirection;
            float _Scale;
            float4 _ClipRect;

            v2f vert(appdata_t v)
            {
                v2f o;
                o.worldPosition = v.vertex;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.texcoord = v.texcoord;
                o.color = v.color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 uv = i.texcoord;
                float rows = max(_Rows, 1.0);
                float cols = max(_Cols, 1.0);
                float2 cellUv = uv * float2(cols, rows);
                float2 cell = floor(cellUv);
                float rnd = frac(sin(dot(cell, float2(12.9898, 78.233))) * 43758.5453);
                float cascade = (_Direction > 0.5) ? (1.0 - uv.x) : (1.0 - uv.y);
                if (_InvertDirection > 0.5)
                {
                    cascade = 1.0 - cascade;
                }
                float threshold = saturate(cascade * 0.65 + rnd * 0.35);
                float progress = saturate(_Progress * 10.0);
                float softness = max(_Softness, 0.0001);
                float mask = saturate((progress - threshold) / softness);
                fixed4 col = _Color * i.color;
                col.a *= mask;
                #ifdef UNITY_UI_CLIP_RECT
                col.a *= UnityGet2DClipping(i.worldPosition.xy, _ClipRect);
                #endif
                return col;
            }
            ENDCG
        }
    }
}
