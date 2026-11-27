Shader "Katana/Elite Skyfall"
{
    Properties
    {
        [Toggle(_GROUND_WAVE)] _GroundWave ("Ground wave", Float) = 0
        [Toggle(_IMPACT_CROWN)] _ImpactCrown ("Ejecta", Float) = 0
        [Toggle(_STRIKE_WAVE)] _StrikeWave ("Sweeping hammer wave", Float) = 0
        [PerRendererData] _WaveFront ("Wave front in metres", Float) = 0
        [PerRendererData] _WaveHalfCells ("Dial segments per half arc", Float) = 8
        [PerRendererData] _StrikeSector ("Start, range and half angle", Vector) = (0,10,.73,0)
        [PerRendererData] _WakeCells ("Wake columns, rows per metre, lifetime distance, sectors", Vector) = (32,3,3.45,24)
        _CrestHeight ("Strike crest height (m)", Range(.35,1.70)) = 1.18
        _CrestDepth ("Strike crest depth (m)", Range(.70,1.65)) = 1.45
        [PerRendererData] _EffectAge ("Age", Float) = 0
        [PerRendererData] _Power ("Effect strength", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+6" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma shader_feature_local _ _GROUND_WAVE _IMPACT_CROWN _STRIKE_WAVE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _EffectAge, _Power, _GroundWave, _ImpactCrown, _StrikeWave, _WaveFront, _WaveHalfCells;
                float4 _StrikeSector, _WakeCells;
                float _CrestHeight, _CrestDepth;
            CBUFFER_END
            struct Attributes { float3 positionOS : POSITION; float2 uv : TEXCOORD0; float4 fragment : TEXCOORD1; float4 color : COLOR; };
            struct Varyings {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float core : TEXCOORD1;
                #if defined(_STRIKE_WAVE)
                    float4 fragment : TEXCOORD2;
                    float3 positionWS : TEXCOORD3;
                #endif
            };
            #if defined(_STRIKE_WAVE)

            float2 WakeGrid(float2 uv)
            {
                float row = uv.y*_WakeCells.y;
                return float2((uv.x*.5+.5)*_WakeCells.x+frac(floor(row)*.618034),row);
            }
            float CellHash(float2 cell)
            {
                float3 v = frac(cell.xyx*float3(.1031,.1030,.0973));
                v += dot(v,v.yzx+33.33);
                return frac((v.x+v.y)*v.z);
            }
            float TearSection(float2 cell) { return .54+.25*CellHash(cell+7.31); }

            // 棱片沿扇面错开。峰值出现在每片自己的尖角，片与片之间贴回地面。
            float2 BurstRib(float side)
            {
                float lane = side*max(1.55,_WaveHalfCells*.48)+.44;
                float seed = CellHash(float2(floor(lane),11.7));
                float corner = .24+.47*seed, u = frac(lane);
                return float2(saturate(min(u/corner,(1.-u)/(1.-corner))),seed);
            }
            float BurstImpulse(float seed, float travel)
            {
                float t = frac(travel/(2.25+1.15*seed)+seed*.83);
                float kick = smoothstep(0.,.11,t)*(1.-smoothstep(.18,.86,t));
                return max(kick,1.-smoothstep(.05,1.35,travel));
            }
            float2 BlastSection(float s, float side, float front, float room, float skin)
            {
                if (s <= 0. || s >= 1.) return 0.;
                float2 rib = BurstRib(side);
                float kick = BurstImpulse(rib.y,front-_StrikeSector.x);
                float ridge = .22+.21*rib.y;
                float wedge = saturate(min(s/ridge,(1.-s)/(1.-ridge)));
                float peak = (.16+.84*rib.x)*(.32+.68*kick);
                peak *= (1.-.91*smoothstep(.77,1.,abs(side))) *
                        (1.-smoothstep(_StrikeSector.y,_StrikeSector.y+_CrestDepth,front));
                float lift = wedge*peak;
                float shear = min(s*_CrestDepth, (.09+.47*rib.x)*wedge*(.5+.5*kick));
                return float2(min(room,shear),lift*skin);
            }
            // 五个角构成有厚度的飞屑。棱面先顺冲力拉长，抛起后露出暗紫背面。
            float3 SplinterCorner(float corner, float3 axis, float seed, float length, float width)
            {
                float3 across = normalize(cross(float3(0.,1.,0.),axis));
                float3 depth = cross(axis,across);
                if (corner < .5) return -axis*length*.31;
                if (corner > 3.5) return axis*length*.76;
                float3 shoulder = -axis*length*.12;
                if (corner < 1.5) return shoulder-across*width;
                if (corner < 2.5) return shoulder+across*width*.85-depth*width*(.45+.4*seed);
                return shoulder+across*width*.21+depth*width;
            }
            #endif
            Varyings Vert(Attributes input)
            {
                Varyings o;
                float3 p = input.positionOS;
                o.core = input.color.r;
                #if defined(_STRIKE_WAVE)
                    float side = input.uv.x, radius = input.uv.y, behind = _WaveFront-radius;
                    float3 radial = float3(sin(side*_StrikeSector.z),0.,cos(side*_StrikeSector.z));
                    float3 tangent = float3(radial.z,0.,-radial.x);
                    float room = frac(input.fragment.z);
                    float cellWidth = max(.01,radius*2.*_StrikeSector.z/_WakeCells.w);
                    float cellSide = frac((side*.5+.5)*_WakeCells.w);
                    if (input.fragment.z >= 5.)
                    {
                        float kind = floor(input.fragment.z), seed = frac(input.fragment.z);
                        bool flare = kind >= 7., initial = kind == 6. || kind == 8.;
                        float elapsed = behind-(flare ? 0. : .06+.15*seed);
                        float life = flare ? (initial ? 1.49 : 1.17) : (initial ? 3.16 : 2.62)+.22*seed;
                        float age = saturate(elapsed/life);
                        o.fragment = float4(input.fragment.xy,input.fragment.z,1.-age);
                        o.core = age;
                        if (elapsed >= 0. && elapsed < life)
                        {
                            float3 right = TransformWorldToObjectDir(UNITY_MATRIX_V[0].xyz);
                            float3 up = TransformWorldToObjectDir(UNITY_MATRIX_V[1].xyz);
                            float thrust = age*(2.-age);
                            float3 delta;
                            if (flare)
                            {
                                float size = (initial ? 1.30 : .64)*(.31+.69*saturate(thrust*2.7));
                                delta = right*(input.fragment.x*size)+up*(input.fragment.y*size*.83);
                                delta.y += .22+size*.20;
                            }
                            else
                            {
                                float sn,cs; sincos(seed*6.283185,sn,cs);
                                float spread = (initial ? .94 : .58)*thrust;
                                float size = (initial ? .75 : .48)*(.31+.80*thrust);
                                delta = (tangent*cs+radial*sn)*spread + right*(input.fragment.x*size);
                                delta += up*(input.fragment.y*size*(.73+.20*seed));
                                delta.y += .13+(.32+.46*seed)*thrust*_CrestHeight;
                            }
                            float forward = dot(delta,radial);
                            delta -= radial*max(0.,forward-max(0.,behind+.12));
                            delta.xz *= min(1.,input.fragment.w/max(.001,length(delta.xz)));
                            delta.y = max(.013,delta.y);
                            p += delta;
                        }
                    }
                    else if (input.fragment.z >= 3.)
                    {
                        float2 cell = floor(WakeGrid(input.uv));
                        float seed = CellHash(cell+47.3), spin = CellHash(cell+13.8);
                        bool impact = input.fragment.z >= 4.;
                        float elapsed = impact ? _WaveFront-_StrikeSector.x : behind-.04-.20*spin;
                        float life = (impact ? 2.25 : 1.78)+.85*seed;
                        float age = saturate(elapsed/life);
                        float live = 1.-smoothstep(.62,1.,age);
                        o.core = age;
                        o.fragment = float4(input.fragment.x>3.5 ? 1. : (input.fragment.x<.5 ? 0. : .23),0.,3.+seed,live);
                        if (elapsed >= 0. && elapsed < life)
                        {
                            float thrust = age*(2.-age);
                            float spread = 2.*CellHash(cell+29.6)-1.;
                            float3 axis = normalize(radial*(.54+.80*spin)+tangent*spread+float3(0.,1.45-2.25*age,0.));
                            float length = (.18+.54*seed*seed)*(impact ? 1.40 : 1.)*(1.-.58*age);
                            float width = (.043+.073*spin)*(impact ? 1.19 : 1.);
                            float3 corner = SplinterCorner(input.fragment.x,axis,spin,length,width)*live;
                            float forward = min(room,min(max(0.,behind)+.12,(.23+.68*spin)*thrust+dot(corner,radial)));
                            float lateral = clamp(spread*.62*thrust+dot(corner,tangent),-cellSide*cellWidth,(1.-cellSide)*cellWidth);
                            float height = (.38+.62*seed)*(impact ? 1.24 : .98)*4.*age*(1.-age)*_CrestHeight;
                            p += radial*forward+tangent*lateral;
                            p.y += forward*input.fragment.w+max(.016,height+.09+corner.y);
                        }
                    }
                    else if (input.fragment.z >= 1.)
                    {
                        float2 cell = floor(WakeGrid(input.uv));
                        float seed = CellHash(cell+4.17), spin = CellHash(cell+18.6);
                        float section = TearSection(cell), detach = section*_CrestDepth;
                        float life = min(1.68+.69*CellHash(cell+36.7),_WakeCells.z-detach-.02);
                        float progress = (behind-detach)/life, age = saturate(progress);
                        float child = step(2.,input.fragment.z);
                        float split = child*saturate((age-.20)/.80);
                        float live = smoothstep(-.015,.065,progress)*(1.-smoothstep(.52,1.,age));
                        live *= lerp(1.,smoothstep(0.,.12,split),child);
                        o.core = age;
                        o.fragment = float4(input.fragment.xy,1.+CellHash(cell+71.43+child*8.),live);
                        if (live > 0.)
                        {
                            float2 start = BlastSection(section,side,radius+detach,room,1.);
                            float drift = clamp(start.x+age*(.17-.71*spin)-.22*split,-radius,room);
                            float lateral = clamp((seed-.5)*(1.32*age-1.07*split),-cellSide*cellWidth,(1.-cellSide)*cellWidth);
                            float angle = (seed-.5)*1.1+(spin-.5)*11.*age;
                            float tilt = .86+(seed-.5)*5.8*age;
                            float2 size = float2(.029+.054*seed*seed,.021+.032*spin)*lerp(1.,.50,child);
                            float2 corner = input.fragment.xy*size*live;
                            float sn,cs; sincos(angle,sn,cs);
                            corner = float2(cs*corner.x-sn*corner.y,sn*corner.x+cs*corner.y);
                            drift = clamp(drift-cos(tilt)*corner.y,-radius,room);
                            lateral = clamp(lateral+corner.x,-cellSide*cellWidth,(1.-cellSide)*cellWidth);
                            p += drift*radial+lateral*tangent;
                            p.y += drift*input.fragment.w+max(.025,start.y*_CrestHeight+
                                    (.27+.51*spin)*4.*age*(1.-age)-.48*age*age+.19*split-sin(tilt)*corner.y);
                        }
                    }
                    else
                    {
                        float2 offset = input.fragment.z < -.5 ? BlastSection(behind/_CrestDepth,side,_WaveFront,
                                                input.fragment.x,input.fragment.y) : 0.;
                        p += radial*offset.x;
                        p.y += offset.y*_CrestHeight+input.fragment.w*offset.x;
                        o.fragment = float4(0.,input.fragment.y,input.fragment.z,offset.y);
                    }
                    o.positionWS = TransformObjectToWorld(p);
                #elif defined(_IMPACT_CROWN)
                    float age = saturate(_EffectAge / .68);
                    float travel = 1.-pow(1.-age,2.6);
                    p.xz *= .26 + travel*.74;
                    p.y *= .28 + 1.1 * sin(pow(age,.72)*3.14159);
                #elif !defined(_GROUND_WAVE)
                    float t = input.uv.y;
                    float angle = input.uv.x * 6.283185;
                    float wobble = sin(3.0 * angle + t * 14.0 - _EffectAge * 38.0)
                                 + .48 * sin(5.0 * angle - t * 21.0 + _EffectAge * 57.0);
                    p.xy *= (.70 + .30 * min(1.4, _Power)) * (1.0 + .12 * t * wobble);
                    p.z *= _Power * (1.0 + .10 * t * wobble);
                #endif
                o.positionCS = TransformObjectToHClip(p);
                o.uv = input.uv;
                return o;
            }

            float Hash(float n) { return frac(sin(n * 127.1 + 17.3) * 43758.5453); }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f*f*(3.-2.*f);
                float n = dot(i, float2(1., 157.));
                return lerp(lerp(Hash(n), Hash(n+1.), f.x), lerp(Hash(n+157.), Hash(n+158.), f.x), f.y);
            }
            #if defined(_STRIKE_WAVE)
            float WaveLine(float distance, float width, float aa)
            {
                return 1.-smoothstep(width-aa,width+aa,abs(distance));
            }

            // 地裂固定在场地上。波前每经过一段折点，只将这一段点亮。
            float GroundFissures(float2 uv, float behind)
            {
                float lane = (uv.x+1.)*max(2.,_WaveHalfCells*.81)+.24;
                float id = floor(lane), seed = CellHash(float2(id,31.9));
                float segment = uv.y*(1.24+.52*seed)+seed*3., t = frac(segment);
                float2 key = float2(id,floor(segment));
                float bend = .52*(lerp(CellHash(key),CellHash(key+float2(0.,1.)),t)-.5);
                float d = frac(lane)-.5-bend, aa = clamp(.56*fwidth(lane),.008,.13);
                float fissure = WaveLine(d,.028,aa);
                float split = d-(t-.26)*(.53+.32*seed)*(seed>.5 ? 1. : -1.);
                float fork = WaveLine(split,.016,aa)*smoothstep(.23,.32,t)*(1.-smoothstep(.65,.93,t));
                return max(fissure,fork)*smoothstep(-.12,.055,behind)*exp2(-1.22*max(0.,behind));
            }
            float ContactFlash(float side, float radius, float travel)
            {
                float angle = side*_StrikeSector.z;
                float2 q = radius*float2(sin(angle),cos(angle))-float2(0.,_StrikeSector.x);
                float r = length(q);
                float ray = (atan2(q.y,q.x+.00001)/6.283185+.5)*11.;
                float seed = CellHash(float2(floor(ray),53.5));
                float reach = (.37+.58*seed)*(.35+.65*saturate(travel*3.3));
                float width = lerp(.19,.025,saturate(r/max(.01,reach)));
                float spokes = (1.-smoothstep(width,width+.055,abs(frac(ray)-.5))) * (1.-smoothstep(reach*.67,reach,r));
                float core = exp2(-r*r/(.025+.055*saturate(travel)));
                return (core+.85*spokes)*(1.-smoothstep(.09,1.55,travel));
            }
            half4 ImpactFlare(Varyings i)
            {
                float2 q = i.fragment.xy;
                float seed = frac(i.fragment.z), age = i.core;
                // 单次短闪：白芯先炸开，参差的放射尖角在烟尘之前熄灭。
                q.x += q.y*(seed-.53)*.74;
                float r = length(q);
                float ray = (atan2(q.y,q.x+.00001)/6.283185+.5)*8.+seed*4.;
                float2 key = float2(floor(ray),seed*17.);
                float tip = .22+.53*CellHash(key+16.74), u = frac(ray);
                float spike = saturate(min(u/tip,(1.-u)/(1.-tip)));
                float reach = .26+.64*CellHash(key);
                float envelope = .21-.09*age+reach*spike*spike;
                float aa = max(.014,.62*fwidth(r-envelope));
                float burst = 1.-smoothstep(envelope-aa,envelope+aa,r);
                float core = 1.-smoothstep(.05,.31,r);
                float halo = exp2(-6.7*r);
                float fade = exp2(-2.45*age)*(1.-smoothstep(.43,1.,age));
                float alpha = saturate(.94*burst+.53*halo)*fade;
                float3 light = float3(.16,.35,1.10)*halo+burst*lerp(float3(.35,.64,1.46),float3(1.61,1.46,1.90),core);
                return half4(light*fade,alpha);
            }
            half4 ImpactDust(Varyings i)
            {
                float2 q = i.fragment.xy;
                float seed = frac(i.fragment.z), age = i.core;
                float2 noiseUV = q*2.65+float2(seed*29.,seed*13.-age*.62);
                float coarse = Noise(noiseUV), grit = Noise(noiseUV*2.9);
                float d = length(q)-(.70+.29*(coarse-.5)+.24*(grit-.5));
                float edge = 1.-smoothstep(-.11,.06,d);
                float patch = .66*coarse+.34*grit;
                float holes = smoothstep(age*.73-.16,age*.73+.04,patch);
                float alpha = edge*holes*(1.-smoothstep(.42,1.,age))*.82;
                float lamp = (1.-smoothstep(.06,.53,age))*saturate(.58-.40*q.y+.35*patch);
                float3 dust = lerp(float3(.021,.023,.047),float3(.109,.119,.165),smoothstep(.28,.78,patch+q.y*.12));
                float rim = (1.-smoothstep(.04,.19,abs(d+.085)))*(.28+.72*patch);
                float3 light = lamp*float3(.125,.18,.42)+rim*lamp*float3(.26,.16,.49);
                return half4((dust+light)*alpha,alpha);
            }
            half4 DigitalWave(Varyings i, bool frontFace)
            {
                if (i.fragment.z >= 3.)
                {
                    float seed = i.fragment.z-3., age = i.core;
                    float3 n = SafeNormalize(cross(ddy(i.positionWS),ddx(i.positionWS)));
                    float facet = saturate(.43+.57*dot(n,float3(-.41,.81,-.42)));
                    float3 color = lerp(float3(.048,.018,.15),float3(.11,.32,.90),facet);
                    color = lerp(color,float3(.34,.075,.79),age*(.40+.47*seed));
                    float hot = i.fragment.x*(1.-smoothstep(.15,.81,age))*(.62+.38*facet);
                    color += hot*float3(.73,.94,1.32);
                    return half4(color*i.fragment.w,i.fragment.w);
                }
                if (i.fragment.z >= 1.)
                {
                    float2 q = i.fragment.xy, a = abs(q);
                    float sdf = max(max(a.x,a.y)-.96,(a.x+a.y-1.58)*.707);
                    float aa = clamp(.55*fwidth(sdf),.018,.29);
                    float alpha = (1.-smoothstep(-aa,aa,sdf))*i.fragment.w;
                    float seed = i.fragment.z-1.;
                    float3 color = lerp(float3(.055,.49,1.43),float3(.47,.07,1.19),saturate(.21+.74*seed+.52*i.core));
                    color *= lerp(.55,1.,smoothstep(-.31,.28,q.y+.48*q.x));
                    color += float3(.48,.58,.76)*smoothstep(-.25,-.04,sdf)*(1.-i.core);
                    return half4(color*alpha,alpha);
                }

                float side = i.uv.x, behind = _WaveFront-i.uv.y, s = behind/_CrestDepth;
                float travel = max(0.,_WaveFront-_StrikeSector.x);
                float edge = 1.-smoothstep(.95,1.,abs(side));
                float2 rib = BurstRib(side);
                if (i.fragment.z > -.5)
                {
                    clip(min(behind+.22,_WakeCells.z-behind));
                    float aa = max(.009,.55*fwidth(behind));
                    float leading = WaveLine(behind-.12*(1.-rib.x),.034,aa)*(.25+.75*rib.x);
                    float cracks = GroundFissures(i.uv,behind);
                    float flash = ContactFlash(side,i.uv.y,travel);
                    float shadow = smoothstep(-.04,.17,behind)*(1.-smoothstep(.50,1.55,behind));
                    float alpha = saturate(.86*leading+.84*cracks+flash+.24*shadow)*edge;
                    float3 light = float3(.14,.59,1.30)*leading + lerp(float3(.15,.49,1.23),float3(.39,.077,.84),
                                   saturate(behind*.73))*cracks + float3(1.08,.98,1.66)*flash;
                    return half4(light*edge,alpha);
                }

                clip(min(s,1.-s));
                float kick = BurstImpulse(rib.y,travel), ridge = .22+.21*rib.y;
                float2 grid = WakeGrid(i.uv), cell = floor(grid);
                float seed = CellHash(cell+7.1);
                float tear = smoothstep(TearSection(cell)-.08,TearSection(cell)+.18,s);
                float2 sub = abs(frac(grid*float2(2.,3.))-.5);
                float tile = max(sub.x,sub.y);
                float remnant = 1.-smoothstep(.07,.47,tile+tear*(.18+.17*seed));
                float remaining = lerp(1.,remnant,tear)*(1.-smoothstep(.90,1.,s));
                float packet = smoothstep(.14,.44,rib.x+.08*(1.-s));
                float cover = remaining*packet*edge*(.69+.31*kick);
                float3 n = SafeNormalize(cross(ddy(i.positionWS),ddx(i.positionWS)));
                if (!frontFace) n = -n;
                float facet = saturate(.46+.54*dot(n,float3(-.43,.81,.40)));
                float aa = clamp(.57*fwidth(s),.005,.055);
                float lip = WaveLine(s-ridge,.022,aa)*(.28+.72*rib.x);
                float seam = WaveLine(s-ridge-.38*(1.-rib.x),.014,aa)*rib.x;
                float2 panel = frac(grid)-.5;
                float split = .48*panel.x+panel.y-.17*sign(panel.x);
                float hotCrack = WaveLine(split,.034,max(.019,.55*fwidth(split)))*smoothstep(.29,.55,s)*(1.-tear);
                float flash = exp2(-2.75*travel)*saturate(1.-abs(side)*2.);
                float3 body = lerp(float3(.021,.018,.13),float3(.044,.19,.46),facet);
                body = lerp(body,float3(.14,.030,.33),smoothstep(.42,.83,s)*.70);
                float3 light = float3(.30,.87,1.55)*lip*(.60+.65*kick)
                             + float3(.15,.36,1.06)*seam + float3(.45,.20,.98)*hotCrack;
                light += float3(.53,.73,1.15)*flash*(.17+lip+.35*hotCrack);

                float stampLane = side*_WaveHalfCells*.54+.17;
                float2 glyph = abs(float2(frac(stampLane+.5)-.5,(s-.53)*3.7));
                float oct = max(max(glyph.x,glyph.y),dot(glyph,float2(.7071,.7071)));
                light += float3(.42,.13,.97)*WaveLine(oct-.14,.017,max(.012,.53*fwidth(oct)))*(1.-tear);

                float opacity = (.47+.25*facet+.13*kick)*smoothstep(0.,.07,s);
                if (i.fragment.z < -1.5)
                {
                    float skin = i.fragment.y;
                    body = lerp(float3(.022,.012,.11),body,skin);
                    light *= .29+.71*smoothstep(.72,.99,skin);
                    cover *= smoothstep(.005,.08,i.fragment.w);
                }
                float alpha = saturate(opacity+.55*lip+.35*seam+.34*hotCrack);
                return half4((body*opacity+light)*cover,alpha*cover);
            }
            #endif

            half4 Frag(Varyings i
                #if defined(_STRIKE_WAVE)
                    , FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC
                #endif
            ) : SV_Target
            {
                #if defined(_STRIKE_WAVE)
                    half4 color = 0.;
                    if (i.fragment.z >= 7.) color = ImpactFlare(i);
                    else if (i.fragment.z >= 5.) color = ImpactDust(i);
                    else color = DigitalWave(i,IS_FRONT_VFACE(face,true,false));
                    return color;
                #elif defined(_GROUND_WAVE)
                    float t = saturate(_EffectAge);
                    float2 p = i.uv * 2. - 1.;
                    float r = length(p);
                    float2 dir = p / max(.001,r);
                    float a = atan2(p.y,p.x);
                    float terrain = Noise(p*18.) * .62 + Noise(p*48.) * .38;
                    float edge = 1.-pow(1.-t,3.1);
                    float grain = Noise(dir*9.7 + r*3.);
                    float d = r - edge * (.87 + .094*grain + .035*sin(a*7.) + .018*terrain);
                    float front = (1.-smoothstep(.003,.020+.017*grain,abs(d))) * smoothstep(.22,.70,grain+terrain*.26);
                    float wake = (1.-smoothstep(.025,.12,abs(d+.085))) * terrain * (.75+.25*sin(a*16.));
                    // Fractures start at the strike point. Each sector has its own length and fork.
                    float sector = (a/6.283185+.5)*19.;
                    float id = floor(sector);
                    float bend = r*10.5;
                    float kink = .39*(lerp(Hash(id*19.+floor(bend)),Hash(id*19.+floor(bend)+1.),frac(bend))-.5);
                    float fissure = abs(frac(sector)-.5+kink);
                    float branch = abs(frac(sector)-.5+kink+(r-.27)*1.65);
                    float split = (1.-smoothstep(.009,.053,branch))*smoothstep(.22,.31,r)*(1.-smoothstep(.39,.62,r));
                    float cracks = max(1.-smoothstep(.014,.075,fissure),split)
                        * (1.-smoothstep(.5,.75,r+.22*Hash(id))) * (1.-smoothstep(edge-.08,edge+.025,r))
                        * smoothstep(.35,.85,_Power);
                    float flash = exp(-r*r/(.007+.025*t))*exp(-t*10.);
                    float fade = 1.-smoothstep(.40,1.,t);
                    float soot = (wake*.8 + cracks*.86) * (1.-smoothstep(.62,1.,t));
                    float light = (front*1.45 + wake*.27 + cracks*(.34+.85*terrain))*fade;
                    float alpha = saturate((front*.87 + soot + flash) * (1.-smoothstep(.96,1.,r)));
                    float3 wave = lerp(float3(.16,.19,1.14),float3(.77,.47,2.20),saturate(front*.8+flash+grain*.2));
                    float3 glow = wave*light + flash*float3(1.01,.86,2.54) + soot*float3(.075,.085,.145);
                    return half4(glow * _Power, alpha * _Power);
                #elif defined(_IMPACT_CROWN)
                    float age = saturate(_EffectAge / .68);
                    float y = i.uv.y;
                    float grit = Noise(i.uv*float2(8.,11.) + float2(i.core*53.,-_EffectAge*5.));
                    float taper = smoothstep(0.,.19,i.uv.x)*(1.-smoothstep(.80,1.,i.uv.x));
                    float sails = smoothstep(age*.6+.04,age*.6+.36,grit*.80 + (1.-y)*.32);
                    float opacity = taper*sails*(1.-smoothstep(.26,1.,age))*(.91-.33*y);
                    float hot = saturate((1.-y)*.85 + grit*.47 - age*.8);
                    float3 smoke = lerp(float3(.09,.10,.15),float3(.40,.42,.58),grit);
                    float3 rim = lerp(smoke,float3(.70,.51,1.86),hot*hot);
                    return half4(rim*opacity,opacity);
                #else
                    float t = i.uv.y;
                    float angle = i.uv.x * 6.283185;
                    float ribs = .5+.5*sin(angle*8. + 2.3*sin(t*12.-_EffectAge*22.) - t*16.);
                    float bands = .5+.5*cos(24.*t-_EffectAge*33. + sin(angle*4.));
                    float fingers = smoothstep(.04,.75,ribs+.25*bands);
                    float body = (1.-smoothstep(.32,1.,t)) * lerp(.40,1.,fingers);
                    float alpha = saturate(body*lerp(.65,.97,i.core) + .22*(1.-t)*i.core);
                    float3 plume = lerp(float3(.11,.14,.98),float3(.71,.20,1.95),bands*.35+fingers*.38);
                    float3 core = lerp(float3(1.13,1.29,2.68),float3(.72,.45,2.05),smoothstep(.05,.75,t));
                    float3 color = lerp(plume,core,saturate(i.core + .32*(1.-smoothstep(0.,.23,t))));
                    return half4(color*alpha,alpha);
                #endif
            }
            ENDHLSL
        }
    }
}
