// 게임 하늘(Sky.shader)과 가까운 구름(Cloud.shader)의 노을·어스름 색을 옮긴 것.
import { THREE, V } from './core.js';

const C = (r, g, b) => new THREE.Color().setRGB(r, g, b, THREE.SRGBColorSpace);
export const LOOKS = {
  sunset: { zenith: C(.45, .43, .68), horizon: C(.96, .68, .55), sun: C(1, .6, .35), lit: C(1, .8, .68), shade: C(.66, .53, .66), elevation: 5, dusk: 0, light: 2.3, lightColor: C(1, .64, .42), ambient: 2.3, top: C(.74, .68, .84), bottom: C(.62, .5, .48), window: 1.1 },
  dusk: { zenith: C(.16, .2, .42), horizon: C(.5, .48, .66), sun: C(1, .55, .42), lit: C(.56, .56, .76), shade: C(.3, .33, .52), elevation: -6, dusk: 1, light: .9, lightColor: C(.6, .66, .92), ambient: 1.45, top: C(.46, .52, .78), bottom: C(.34, .35, .48), window: 1.8 },
};
const toSun = e => { const a = e * Math.PI / 180; return V(.985 * Math.cos(a), Math.sin(a), -.17 * Math.cos(a)).normalize(); };
const NOISE = `float hash(vec3 p){p=fract(p*.3183099+.1);p*=17.;return fract(p.x*p.y*p.z*(p.x+p.y+p.z));}
float noise(vec3 x){vec3 i=floor(x),f=fract(x);f=f*f*(3.-2.*f);return mix(mix(mix(hash(i),hash(i+vec3(1,0,0)),f.x),mix(hash(i+vec3(0,1,0)),hash(i+vec3(1,1,0)),f.x),f.y),mix(mix(hash(i+vec3(0,0,1)),hash(i+vec3(1,0,1)),f.x),mix(hash(i+vec3(0,1,1)),hash(i+vec3(1,1,1)),f.x),f.y),f.z);}`;

export class Sky {
  constructor(scene) {
    const color = () => ({ value: C(0, 0, 0) }), u = this.u = { zenith: color(), horizon: color(), sun: color(), lit: color(), shade: color(), dir: { value: V() }, dusk: { value: 0 }, time: { value: 0 } };
    this.dome = new THREE.Mesh(new THREE.SphereGeometry(300, 32, 20), new THREE.ShaderMaterial({
      uniforms: u, side: THREE.BackSide, depthWrite: false, depthTest: false,
      vertexShader: 'varying vec3 vD; void main(){ vD=position; gl_Position=projectionMatrix*modelViewMatrix*vec4(position,1.); }',
      fragmentShader: `uniform vec3 zenith,horizon,sun,lit,shade,dir; uniform float dusk,time; varying vec3 vD; ${NOISE}
        float fbm(vec3 p){float s=0.,a=.56;for(int i=0;i<4;i++){s+=a*noise(p);p=p*2.02+vec3(13.1,7.7,3.3);a*=.42;}return s;}
        float lobes(vec2 p,float t){vec2 c=floor(p),f=fract(p);float n=1.;for(int y=-1;y<=1;y++)for(int x=-1;x<=1;x++){vec2 o=vec2(x,y),s=vec2(hash(vec3(c+o,1.7)),hash(vec3(c+o,9.2)));n=min(n,length(o+.5+.35*sin(t+6.2831853*s)-f));}return 1.-n;}
        float thick(vec2 p){float c=clamp(.45+(noise(vec3(p*.23,time*.35+5.))-.5)*.6,0.,1.);float l=lobes(p*3.,time*6.)*.7+lobes(p*7.+17.,time*9.)*.3;return (fbm(vec3(p,time))+(l-.55)*.28-mix(.78,.22,c))*7.;}
        void main(){
          vec3 d=normalize(vD); float h=d.y; vec3 c=mix(horizon,zenith,pow(clamp(h,0.,1.),.45)*smoothstep(-.02,.16,h)); float sd=clamp(dot(d,dir),-1.,1.),to=pow(max(sd,0.),6.),low=1.-clamp(dir.y*2.5,0.,1.);
          c+=sun*to*(.08+.32*low)*(1.-clamp(h*1.5,0.,1.)); float a=acos(sd),e=max(fwidth(a),1e-4),ab=smoothstep(-e,e,h);
          c+=(sun*(pow(max(sd,0.),300.)*.6+pow(max(sd,0.),40.)*.25)+mix(vec3(1),sun,.35)*1.4*(1.-smoothstep(.0436-e,.0436+e,a)))*ab;
          vec2 p=d.xz/(max(h,0.)+.12)*1.6-vec2(time*2.,3.); float k=thick(p),cv=smoothstep(0.,max(fwidth(k)*1.5,.02),k),dm=sqrt(clamp(k,0.,1.));
          vec2 sl=(vec2(sqrt(clamp(thick(p+vec2(.02,0)),0.,1.)),sqrt(clamp(thick(p+vec2(0,.02)),0.,1.)))-dm)/.02; vec3 n=normalize(-d+vec3(-sl.x,0.,-sl.y)*.03+vec3(0,.25,0));
          float l=smoothstep(.05,.75,dot(n,dir)*.5+.5)*(1.-.8*dusk); vec3 w=mix(shade,lit,l)*mix(1.,mix(1.,.55,clamp(k,0.,1.)),.4)+lit*pow(1.-dm,3.)*.3+sun*to*.35;
          c=mix(c,w,cv*smoothstep(.02,.22,h)); gl_FragColor=vec4(c,1.);
          #include <colorspace_fragment>
        }`,
    }));
    this.dome.renderOrder = -10; this.dome.frustumCulled = false; scene.add(this.dome);
    // 둥근 덩어리를 겹친 가까운 구름. 게임과 같은 높이(85~125 m)와 크기(50~85 m).
    const mat = new THREE.ShaderMaterial({
      uniforms: u,
      vertexShader: `varying vec3 vN,vW,vM; uniform float time; ${NOISE}
        void main(){ vec4 w=modelMatrix*instanceMatrix*vec4(position,1.); vN=normalize(mat3(modelMatrix)*mat3(instanceMatrix)*normal); w.xyz+=vN*(noise(w.xyz*.09+time*9.)-.5)*3.2; vW=w.xyz; vec3 o=w.xyz-modelMatrix[3].xyz; vM=normalize(vec3(o.x*.6,o.y*1.3-4.,o.z*.6)); gl_Position=projectionMatrix*viewMatrix*w; }`,
      fragmentShader: `uniform vec3 zenith,horizon,sun,lit,shade,dir; uniform float dusk; varying vec3 vN,vW,vM;
        void main(){
          vec3 m=normalize(vN),n=normalize(m*.6+normalize(vM)*.75),e=normalize(vW-cameraPosition); float l=smoothstep(.05,.85,dot(n,dir)*.5+.5)*(1.-.75*dusk); l=max(l,.35*smoothstep(0.,1.,n.y)); vec3 c=mix(shade,lit,l)*mix(.8,1.,smoothstep(-.8,.5,n.y));
          float rim=pow(1.-max(dot(m,-e),0.),4.); c+=lit*rim*.16*(.25+pow(max(dot(e,dir),0.),4.)*1.4*(1.-dusk));
          c=mix(c,mix(horizon,zenith,pow(clamp(e.y,0.,1.),.45)),smoothstep(130.,300.,length(vW-cameraPosition))*.75); gl_FragColor=vec4(c,1.);
          #include <colorspace_fragment>
        }`,
    });
    this.clouds = new THREE.Group(); scene.add(this.clouds); let seed = 7; const rnd = () => (seed = seed * 16807 % 2147483647) / 2147483647;
    for (const [x, y, z, s] of [[122, 98, 26, 34], [150, 106, 128, 46], [60, 88, 96, 30], [70, 112, -62, 38], [-40, 92, 60, 34], [205, 92, -30, 40]]) {
      const n = 34, o = new THREE.InstancedMesh(new THREE.SphereGeometry(1, 28, 20), mat, n), m = new THREE.Matrix4(), yaw = rnd() * 3; o.frustumCulled = false;
      for (let i = 0; i < n; i++) {
        const a = i / (n - 1) * 2 - 1, r = s * (.11 + .17 * (1 - a * a) * (.5 + rnd() * .5) + rnd() * .05), q = (rnd() - .5) * s * .62 * (1.2 - a * a), b = a * s * .95;
        m.makeScale(r, r * .82, r); m.setPosition(Math.cos(yaw) * b - Math.sin(yaw) * q, r * .45 + rnd() * s * .3 * (1 - a * a), Math.sin(yaw) * b + Math.cos(yaw) * q); o.setMatrixAt(i, m);
      }
      o.position.set(x, y, z); this.clouds.add(o);
    }
  }
  set(name) { const k = LOOKS[name]; for (const n of ['zenith', 'horizon', 'sun', 'lit', 'shade']) this.u[n].value.copy(k[n]); this.u.dusk.value = k.dusk; this.u.dir.value.copy(toSun(k.elevation)); return k; }
  update(t, camera) { this.u.time.value = 2 + t * .006; this.dome.position.copy(camera.position); this.clouds.position.x = -t * 2.5; }
}
