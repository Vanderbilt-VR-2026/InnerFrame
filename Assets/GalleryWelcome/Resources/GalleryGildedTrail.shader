Shader "InnerFrame/Gallery/GildedTrail"
{
    Properties { _Sweep("Brush progress, clock, distance, opacity", Vector) = (1,0,0,1) }
    SubShader
    {
        Tags { "Queue"="Transparent+12" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            float4 _Sweep;
            float _PathMetres;
            struct Input
            {
                float4 pos:POSITION;
                float4 uv:TEXCOORD0;
                float4 move:TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Output
            {
                float4 pos:SV_POSITION;
                float4 uv:TEXCOORD0;
                float4 light:TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Output vert(Input v)
            {
                Output o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(Output,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.uv=v.uv;
                float3 p=mul(unity_ObjectToWorld,v.pos).xyz;
                float kind=v.uv.w;
                float clock=_Sweep.y;
                float seed=v.move.y;
                float phase=6.2831853*seed;
                float flicker=.5+.5*sin(clock*(2.0+seed*3.1)+phase*11.75);
                float3 view;
                if(kind>.5)
                {
                    float glide=frac(seed*71.7+clock*(.24+seed*.12));
                    p.xz+=v.move.zw*(glide-.5)*.24;
                    p.y+=kind>2.5 ? .008*sin(clock*1.8) : .017*sin(clock*1.73+phase*3.1);
                    float twinkle=(kind>2.5) ? .96+.04*sin(clock*2.8) :
                        (.42+.58*flicker)*smoothstep(0,.18,glide)*(1-smoothstep(.80,1,glide));
                    view=mul(UNITY_MATRIX_V,float4(p,1)).xyz;
                    view.xy+=v.uv.xy*v.move.x*(.80+.20*twinkle);
                    o.light=float4(twinkle,seed,0,0);
                }
                else
                {
                    view=mul(UNITY_MATRIX_V,float4(p,1)).xyz;
                    o.light=float4(1,0,0,0);
                }
                o.pos=mul(UNITY_MATRIX_P,float4(view,1));
                o.light.z=smoothstep(.24,.86,-view.z);
                return o;
            }

            float4 frag(Output i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float t=i.uv.z;
                float kind=i.uv.w;
                float front=_Sweep.x*1.035-t;
                float fade=_Sweep.w*i.light.z*smoothstep(-.014,.03,front) * smoothstep(_Sweep.z-.18,_Sweep.z+.34,t*_PathMetres);
                float clock=_Sweep.y;
                if (kind>.5)
                {
                    float2 xy=abs(i.uv.xy);
                    float r=length(xy);
                    float soft=saturate(1-r);
                    float glow=soft*soft*soft;
                    float diamond=0;
                    float core=1-smoothstep(.03,.30,r);
                    if (kind>1.5)
                    {
                        float axis=min(xy.x,xy.y);
                        float span=max(xy.x,xy.y);
                        float bevel=max(.006,.042*(1-span)*(1-span));
                        diamond=(1-smoothstep(bevel,bevel+.014+fwidth(axis)*.65,axis))*soft;
                        diamond+=saturate(1-(sqrt(xy.x)+sqrt(xy.y))*1.82);
                        core=1-smoothstep(.028,.13,r);
                    }
                    float3 gold=float3(1,.40,.025);
                    if (i.light.y<.067 && kind<2.5) gold=float3(.23,.55,1);
                    float3 radiance=gold*(glow*1.5+diamond*1.12)+float3(1,.89,.54)*(core*1.7+diamond*.96);
                    return float4(radiance*(fade*i.light.x),0);
                }

                float s=i.uv.y, x=i.uv.x;

                // Long ridges of thick oil, fine dragged bristles and intermittent dry edges.
                float grain=x+.031*sin(s*5.4+x*4)+.011*sin(s*9+x*7)+.003*sin(s*22-x*4);
                float w=abs(grain);
                float b=sin(41*grain+2.3*s+1.95*sin(11*grain+s*2.2)+.7*sin(27*grain-s*3));
                float fine=sin(103*grain-3.5*s+.9*sin(31*grain+4*s));
                float grit=sin(167*grain+sin(80*s+11*grain)*.75);
                float aa=saturate(1-fwidth(grain)*15.0);
                float fibres=.55*b+aa*(.32*fine+.13*grit);
                float grainEdge=.78+.074*sin(13*s+x*22)+.15*fibres+.028*sin(31*s);
                float opacity=1-smoothstep(grainEdge-.07,grainEdge+.045,w);
                float bristle=smoothstep(.35,.84,fibres)*(1-smoothstep(.85,1.27,w));
                opacity=max(opacity,bristle*.94);
                float highlight=smoothstep(.24,.9,fibres);
                float mass=.5+.5*sin(grain*11+1.25*sin(s*2.4)+.4*sin(grain*29+s*4));
                float light=saturate(.34+.43*fibres+.33*mass-.13*w+.19*sin(grain*22+s*3));
                float3 pigment=lerp(float3(.63,.084,.003),float3(1.18,.56,.034),light);
                pigment+=float3(.57,.45,.17)*highlight;
                float rim=1-smoothstep(.013,.06,abs(w-.96+.046*sin(s*6+x)));
                float wash=exp2(-w*w*1.45);
                float sweep=pow(saturate(.5+.5*cos(2.6*s-4.1*clock+grain*.9)),6);
                float leading=1-smoothstep(.0,.065,abs(front));
                float3 sheen=float3(1,.51,.064)*(wash*(.11+.14*sweep+.45*leading)
                            +rim*(.13+.13*sin(s*8))+highlight*.12*wash);
                float a=opacity*.975;
                return float4((pigment*a+sheen)*fade, a*fade);
            }
            ENDCG
        }
    }
}
