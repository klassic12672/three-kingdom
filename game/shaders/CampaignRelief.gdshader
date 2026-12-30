shader_type canvas_item;
render_mode unshaded;

// The atlases and site table are numeric data, never sRGB art.
uniform sampler2D relief : filter_linear, repeat_disable;
uniform sampler2D plains_detail : filter_linear, repeat_disable;
uniform sampler2D divisions : filter_linear, repeat_disable;
uniform sampler2D locality_sites : filter_nearest, repeat_disable;
uniform vec4 view;
uniform vec2 screen_size;
uniform float magnification;
uniform float district_layer;
uniform float region_focus;
uniform float district_focus;
uniform float locality_layer;
uniform float locality_focus;
uniform bool locality_preview;
uniform bool administration;
uniform bool has_divisions;

float hash(vec2 p) {
    vec3 q = fract(p.xyx * vec3(.1031,.1030,.0973));
    q += dot(q, q.yxz + 33.33);
    return fract((q.x+q.y)*q.z);
}

float cloud(vec2 p) {
    vec2 q=floor(p);
    vec2 f=fract(p);
    f=f*f*(3.0-2.0*f);
    return mix(mix(hash(q),hash(q+vec2(1,0)),f.x),
               mix(hash(q+vec2(0,1)),hash(q+vec2(1)),f.x),f.y);
}

float band(float value, float center, float width, float fade) {
    return 1.0-smoothstep(width,width+fade,abs(value-center));
}

float wave(vec2 uv) {
    vec2 p = fract(uv) - .5;
    return band(length(vec2(p.x, p.y*.70)), .43, .006, .035) * smoothstep(.0, .12, -p.y);
}

// Keep the coordinate metric identical to LocalityPartition.Warp for picking.
vec2 locality_metric(vec2 p) {
    return p+vec2(
        1.7*sin(.17*p.y+.047*p.x)+.47*sin(.53*p.y-.31*p.x),
        1.6*sin(.19*p.x-.058*p.y)+.43*sin(.57*p.x+.24*p.y));
}

// Restrict the nearest-site search to the district under this fragment.
// The two closest sites give a continuous distance to their shared edge.
vec2 locality_cell(vec2 p, int district) {
    vec2 query=locality_metric(p);
    int count=int(texelFetch(locality_sites,ivec2(0,district),0).r);
    vec3 nearest=vec3(0.);
    vec2 second=vec2(0.);
    float d1=1.e10;
    float d2=1.e10;
    for(int i=1;i<=count;i++) {
        vec3 site=texelFetch(locality_sites,ivec2(i,district),0).rgb;
        vec2 delta=query-site.xy;
        float d=dot(delta,delta);
        if(d<d1) {
            d2=d1;
            second=nearest.xy;
            d1=d;
            nearest=site;
        } else if(d<d2) {
            d2=d;
            second=site.xy;
        }
    }
    return vec2(nearest.z,(d2-d1)/max(.001,2.*length(second-nearest.xy)));
}

void fragment() {
    vec2 uv=view.xy+UV*view.zw;
    vec2 dp=view.zw/screen_size;
    vec2 q=uv*vec2(50.,30.);
    float fibres=hash(floor(UV*screen_size))-.5;
    float haze=cloud(q*.65)*.5+cloud(q*2.7)*.27+cloud(q*14.)*.16+cloud(q*38.)*.07;
    float paper=cloud(q*68.0)-.5;
    vec2 spread=dp*.25;
    vec4 terrain=.25*(texture(relief,uv+spread)+texture(relief,uv-spread)+
                       texture(relief,uv+vec2(spread.x,-spread.y))+texture(relief,uv+vec2(-spread.x,spread.y)));
    // Ease into native 15 arc-second spacing in the 108–118°E, 31–39°N inset.
    vec2 inset=(q-vec2(23.,6.))/vec2(10.,8.);
    vec2 blend=smoothstep(vec2(.0),vec2(.16),min(inset,1.-inset));
    float detail=blend.x*blend.y*smoothstep(1.7,5.7,magnification);
    if(detail>0.) {
        terrain=mix(terrain,texture(plains_detail,inset),detail);
    }
    float hei=terrain.r;
    float slope=(terrain.g*255.-142.)/150.;
    float coast=terrain.b*255.-128.;
    float water=(1.-terrain.a)*1.06;
    float land=smoothstep(-5.,5.,coast);
    vec4 areas=texture(divisions,uv);
    vec2 ids=floor(texelFetch(divisions,ivec2(uv*vec2(textureSize(divisions,0))),0).rg*255.+.5);
    float id=ids.x;
    // Mineral pigments: pale ochre plains, green lowlands, malachite ridges and stone.
    float south=smoothstep(.19,.86,uv.y+.23*(haze-.5));
    float west=1.-smoothstep(.14,.48,uv.x);
    float dry=clamp((1.-south)*.74+west*.69+(haze-.5)*1.5,0.,1.);
    vec3 loess=mix(vec3(.65,.76,.53),vec3(.92,.79,.54),dry);
    vec3 pine=mix(vec3(.21,.43,.36),vec3(.59,.56,.39),dry*dry);
    vec3 plains=mix(vec3(.85,.82,.61),vec3(.97,.84,.62),dry);
    vec3 ground=mix(plains,loess,smoothstep(.018,.23,hei));
    float uplands=smoothstep(.13,.43,hei+.095*(haze-.5)+.15*abs(slope));
    ground=mix(ground,pine,uplands);
    ground=mix(ground,vec3(.59,.53,.42),smoothstep(.52,.89,hei));
    ground=mix(ground,vec3(.94,.88,.73),smoothstep(.87,1.,hei+slope*.06));
    ground+=vec3(.22,.19,.13)*(haze-.5)+vec3(.055,.044,.034)*paper;
    vec3 lit=vec3(1.,.938,.738);
    vec3 shadow=vec3(.048,.155,.164);
    float light=max(slope,0.);
    float dark=max(-slope,0.);
    ground=mix(ground,lit,min(.90,light*1.48));
    ground=mix(ground,shadow,min(.80,dark*1.15));
    // Thin broken brush lines on the shadow faces, more visible at close scale.
    float etch=abs(fract(hei*55.+paper*.06)-.5);
    ground-=.115*band(etch,.0,.02,.13)*smoothstep(.07,.44,dark)*smoothstep(1.15,4.,magnification);
    float d=abs(coast);
    vec3 sea=mix(vec3(.126,.295,.335),vec3(.262,.526,.538),1.-smoothstep(20.,140.,d));
    sea=mix(sea,vec3(.54,.711,.625),1.-smoothstep(6.,34.,d));
    sea+=(haze-.5)*vec3(.11,.155,.145);
    vec2 waves=q*vec2(.85,1.5)*sqrt(magnification);
    sea+=(wave(waves)+wave(waves+vec2(.5,.5)))*.046;
    float blur=clamp(4.0/magnification,.55,4.);
    sea+=vec3(.20,.18,.127)*(band(d,14.,.5,blur)+.64*band(d,21.,.55,blur)+.35*band(d,27.,.52,blur));
    sea=mix(sea,vec3(.98,.89,.68),.95*band(d,5.,1.,blur));
    ground=mix(ground,vec3(.25,.255,.164),.78*band(coast,4.,1.,blur));
    // These lines express geographic grouping only, never faction ownership.
    bool inside=has_divisions && id>0.5;
    float inking=has_divisions ? (administration ? 1.0 : mix(.75,.33,smoothstep(2.,8.,magnification))) : 0.;
    float thick=clamp(1.0/magnification,.1,1.);
    float r=areas.b*21.25;
    float t=(areas.a*255.-64.)/8.88;
    float edge=1.-smoothstep(.18, .46+2.1*thick,r);
    float trim=band(r,.55+1.7*thick,.13,.42+1.35*thick);
    float high=0.;
    float locality_rim=0.;
    if(inside) {
        vec3 tint=.58+.28*cos(vec3(.36,2.0,4.8)+id*2.4);
        ground=mix(ground,ground*(.45+tint),administration ? .42 : .155);
        if(abs(region_focus-id)<.1 || abs(district_focus-ids.y)<.1) {
            high=1.;
            ground=mix(ground,vec3(.98,.69,.27),.32);
        }
        ground=mix(ground,vec3(.21,.244,.15),.12*(1.-smoothstep(.0,13.,r)));
        if(locality_layer>0. && ids.y>0.) {
            vec2 grid=vec2(textureSize(divisions,0));
            vec2 cell=locality_cell(uv*grid,int(ids.y));
            float pixels=cell.y/(length(dp*grid)*.7071);
            float fine=1.-smoothstep(.15,1.22,pixels);
            float weight=locality_layer*smoothstep(0.,.42,t);
            ground=mix(ground,vec3(.99,.90,.69),.52*weight*band(pixels,1.,.22,.82));
            ground=mix(ground,vec3(.18,.16,.12),fine*weight*.67);
            if(abs(cell.x-locality_focus)<.5) {
                ground=mix(ground,vec3(1.,.69,.24),locality_preview ? .23 : .45);
                float rim=min(pixels,t/(length(dp*grid)*.7071));
                locality_rim=1.-smoothstep(.85,locality_preview ? 1.6 : 2.6,rim);
            }
        }
        float line=1.-smoothstep(.12,.42+1.23*thick,t);
        ground=mix(ground,vec3(.20,.16,.1),district_layer*line*.65);
    } else {
        ground=mix(ground,vec3(.78,.694,.52)+slope*.32,.46);
    }
    ground=mix(ground,vec3(1.,.885,.60),trim*inking*.80);
    ground=mix(ground,mix(vec3(.267,.145,.098),vec3(.853,.266,.082),high),edge*inking);
    // Keep a selected cell traceable where it meets a heavier parent boundary.
    ground=mix(ground,vec3(.72,.17,.055),locality_rim);
    // Thin tributaries and stronger double-banked trunk rivers.
    vec3 river=mix(vec3(.085,.267,.294),vec3(.24,.625,.657),smoothstep(.28,.86,water));
    ground=mix(ground,river,smoothstep(.026,.32,water)*.97);
    ground+=.065*band(water,.19,.02,.065);
    vec3 c=mix(sea,ground,land);
    // Frayed edges of the paper wash, concentrated along the margins of the atlas.
    vec2 flow=vec2(q.x,q.y+1.4*haze+sin(q.x*.8)*.27);
    float veil = cloud(flow*vec2(.41,1.45))*.55+cloud(flow*vec2(.9,2.95))*.26+haze*.38;
    float edge_fog=1.-smoothstep(.05,.42,uv.x);
    c=mix(c,vec3(.95,.867,.682),smoothstep(.48,.98,veil)*(.07+.53*edge_fog+.145*(inside ? 0.:1.))*(1.-smoothstep(1.,3.,magnification)));
    float vignette=pow(max(0.,1.-16.*UV.x*UV.y*(1.-UV.x)*(1.-UV.y)),2.);
    c=mix(c,vec3(.09,.079,.042),vignette*.30);
    c+=fibres*.048;
    COLOR=vec4(c,1.);
}
