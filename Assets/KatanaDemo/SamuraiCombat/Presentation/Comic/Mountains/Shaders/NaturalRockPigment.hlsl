#ifndef KATANA_NATURAL_ROCK_INCLUDED
#define KATANA_NATURAL_ROCK_INCLUDED

TEXTURE2D(_RockPigment);
SAMPLER(sampler_RockPigment);

// Three projections keep the bedding continuous over a cliff lip or the crown of a boulder.
// The packed channels are plane value, broken fissures, pale mineral edges and lichen.
half3 NaturalRock(half3 color, float3 world, half3 normal, float exposure)
{
    float3 p = world * _RockFrequency;
    float2 bedding = float2(p.x*.34 + p.z*.29, p.y*.55 - p.z*.16);
    half4 weather = SAMPLE_TEXTURE2D(_RockPigment, sampler_RockPigment,
                                     bedding + float2(.23,.59));
    p += float3(weather.a-.28,weather.r-.5,weather.a-.28)*float3(.14,.23,-.12);
    float3 axis = normal * normal;
    axis *= axis;
    axis /= max(dot(axis, float3(1,1,1)), .001);
    half4 rock = SAMPLE_TEXTURE2D(_RockPigment, sampler_RockPigment, p.zy + float2(.27,.61)) * axis.x
               + SAMPLE_TEXTURE2D(_RockPigment, sampler_RockPigment, p.xz + float2(.72,.19)) * axis.y
               + SAMPLE_TEXTURE2D(_RockPigment, sampler_RockPigment, p.xy + float2(.43,.37)) * axis.z;
    float lod = 1 - smoothstep(22, 125, distance(world, _WorldSpaceCameraPos)*_RockFrequency);
    float strength = exposure * _RockFinish;
    float pigment = rock.r - .5;
    float fracture = smoothstep(.24,.69,weather.r+.16*weather.a);
    half3 value = color * (1 + strength*(pigment*.53 + (weather.r-.5)*.17
                          - rock.g*(.10+.32*fracture)*lod + rock.b*.24*fracture*lod));
    value *= 1 + strength*pigment*half3(.20,.025,-.18);
    float shelf = smoothstep(.30,.86,normal.y);
    float moss = rock.a*shelf*_RockLichen*strength;
    return lerp(value, value*half3(.88,1.075,.72), moss);
}
#endif
