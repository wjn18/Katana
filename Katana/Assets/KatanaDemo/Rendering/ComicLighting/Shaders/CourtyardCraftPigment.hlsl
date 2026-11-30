#ifndef KATANA_COURTYARD_CRAFT_INCLUDED
#define KATANA_COURTYARD_CRAFT_INCLUDED
TEXTURE2D(_CraftPigment);
SAMPLER(sampler_CraftPigment);

// XY follow the fitted member in metres. Z marks broad plank fields or masonry
// faces. W is a per-piece offset so adjacent rails do not repeat the same knot.
half3 CourtyardCraftColor(half3 color, ComicVaryings input, half3 normal)
{
    float2 p=input.craft.xy;
    float wide=input.craft.z, seed=input.craft.w;
    float2 offset=float2(seed*.73,seed*.41);
    float3 view=GetWorldSpaceNormalizeViewDir(input.positionWS);
    float grazing=1-saturate(abs(dot(view,normal)));
    float mark=0;
    half3 tint=1;
    if (_CraftKind < 2.5)
    {
        float row=floor(p.x/.235);
        float rowInk=frac(sin(row*13.432+seed*19.7)*9157.61);
        float2 uv=p*float2(1.48,.46)+offset+wide*rowInk*float2(.49,.88);
        half4 pigment=SAMPLE_TEXTURE2D_GRAD(_CraftPigment,sampler_CraftPigment,uv,
            ddx(p)*float2(1.48,.46),ddy(p)*float2(1.48,.46));
        float seam=0;
        if (wide>.5)
        {
            float joint=p.y/2.42 + rowInk;
            float end=abs(frac(joint+.5)-.5);
            float foot=max(fwidth(p.y)/2.42,.0001);
            float butt=saturate((.0015-end)/foot+.5)*(1-smoothstep(.035,.12,foot));
            seam=max(TempleGroove(p.x/.235,.0095),butt);
        }
        float grain=((pigment.r-.5)*.46-pigment.g*.23)*(1-.24*wide);
        mark=grain*(1-.62*step(1.5,_CraftKind)) + wide*((rowInk-.5)*.13-seam*.39);
        tint+=half3(.095,.012,-.074)*(pigment.r-.5);
    }
    else
    {
        half4 pigment=SAMPLE_TEXTURE2D(_CraftPigment,sampler_CraftPigment,p*.79+offset);
        float tone=pigment.b-.5, edge=pigment.a-.5;
        if (_CraftKind<3.5) // lime wash
            mark=tone*.17+edge*.048;
        else if (_CraftKind<4.5) // shoji and lantern paper
        {
            mark=tone*.29+edge*.12;
            tint+=half3(.052,.004,-.065)*tone;
        }
        else if (_CraftKind<5.5) // dressed and cut stone
        {
            float course=p.y/.34;
            float phase=floor(course)*.5;
            float end=abs(frac(p.x/.77+phase+.5)-.5);
            float foot=max(fwidth(p.x/.77),.0001);
            float joint=max(TempleGroove(course,.014),saturate((.008-end)/foot+.5));
            mark=tone*.36+edge*.23-wide*joint*.29;
            if (_PavingStrength>.5 && normal.y>.72)
            {
                float2 field=TransformWorldToObject(input.positionWS).xz;
                float row=floor(field.y/.71);
                float u=field.x/1.34+frac(row*.5);
                float2 cell=float2(floor(u),row);
                float shade=frac(sin(dot(cell,float2(12.79,39.14)))*4375.13);
                float perimeter=max(TempleGroove(u,.0055),TempleGroove(field.y/.71,.0085));
                float lip=TempleGroove(field.y/.71-.015,.006);
                mark+=_PavingStrength*((shade-.5)*.115-perimeter*.37+lip*.12);
            }
        }
        else if (_CraftKind<6.5) // dull metalwork with a drawn edge light
        {
            mark=tone*.28+edge*.14+.18*smoothstep(.48,.89,grazing);
            tint+=half3(-.05,.055,.02)*smoothstep(.02,.26,edge);
        }
        else // fired tile, read as a solid colour at a distance
            mark=tone*.23+edge*.11+.075*smoothstep(.55,.9,grazing);
    }
    float detail=1-smoothstep(24,83,distance(input.positionWS,_WorldSpaceCameraPos));
    return color*(1+_CraftStrength*mark*detail)*lerp(1,tint,_CraftStrength*detail);
}
#endif
