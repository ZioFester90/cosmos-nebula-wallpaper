// The Cosmos Nebula sky as a desktop wallpaper, all drawn with WebGL2 at 30 frames a
// second: tiny stars made with the theme's own recipe (tools/gen-scene.js), and over
// them a port of hooks/sky.ts: the nebula, the rare shooting star and the space dust.
// Keep the math in step with those two files.
//
// The stars used to be an animated SVG under the canvas, but the page then redrew the
// whole SVG at the screen's own refresh rate (180 times a second on a fast monitor),
// which cost far more than the stars themselves. Here they move and twinkle with the
// rest of the frame.
//
// One sky for the whole desktop, at the same scale in real pixels everywhere, so stars
// are the same size on every screen and the nebula runs on from one monitor into the
// next. One window covers every monitor; see MONITORS below.
// As in the theme's shader, the nebula's coordinates run from the bottom up.
// There is no pointer light here: a wallpaper behind the desktop icons gets no
// mouse input.
const q = new URLSearchParams(location.search)
const num = (key, fallback) => (q.has(key) && Number.isFinite(Number(q.get(key))) ? Number(q.get(key)) : fallback)
const N = num('n', 1)

// One window shows every monitor: the host passes them (mons=x,y,w,h;... in real
// pixels) and the whole desktop's bounds (vx, vy, vw, vh). The window keeps its size;
// while a game fills a monitor, the host says so in a small file (state=its URL), and
// the page stops working out the gas there, then fades it back in when it is free.
// (Should the window ever cover fewer monitors, the page works out which ones from
// its own size.)
const MONITORS = (q.get('mons') || '')
  .split(';')
  .map(s => s.split(',').map(Number))
  .filter(m => m.length === 4 && m.every(Number.isFinite))
  .map(([x, y, w, h]) => ({ x, y, w, h }))
const DESK = { x: num('vx', 0), y: num('vy', 0), w: num('vw', 0), h: num('vh', 0) }
// Where this window sits on the desktop, real pixels, and the monitors it shows.
const view = { x: num('x', DESK.x), y: num('y', DESK.y), monitors: [] }

function placeView(W, H) {
  let best = null
  for (let mask = 1; mask < 1 << MONITORS.length; mask++) {
    const set = MONITORS.filter((_, i) => mask & (1 << i))
    const x0 = Math.min(...set.map(m => m.x))
    const y0 = Math.min(...set.map(m => m.y))
    const x1 = Math.max(...set.map(m => m.x + m.w))
    const y1 = Math.max(...set.map(m => m.y + m.h))
    const fits = Math.abs(x1 - x0 - W) <= 2 && Math.abs(y1 - y0 - H) <= 2
    if (fits && (best === null || set.length > best.set.length)) {
      best = { x: x0, y: y0, set }
    }
  }
  if (best !== null) {
    view.x = best.x
    view.y = best.y
    view.monitors = best.set
  } else {
    view.monitors = [{ x: view.x, y: view.y, w: W, h: H }]
  }
}

// What the app last wrote (state=its file URL): which monitors are paused, each
// monitor's gas easing toward it, and the look chosen in its settings window.
const STATE = q.get('state')
let pausedNow = MONITORS.map(() => false)
// (from 0: at the start the gas comes in over the stars of the still picture)
const level = new Map(MONITORS.map(m => [m, 0]))
// The look, as the settings window sets it; these are the defaults.
const look = {
  brightness: 1,
  colorCycle: 70,
  motion: 1,
  starDensity: num('density', 1),
  shootingStars: 'normal',
  dust: true,
  planet: q.get('planets') === '1',
  fps: 30,
  halfNebula: false,
}
async function readState() {
  if (!STATE) {
    return
  }
  try {
    const answer = await fetch(STATE, { cache: 'no-store' })
    const state = await answer.json()
    if (Array.isArray(state.paused)) {
      pausedNow = MONITORS.map((_, i) => state.paused[i] === true)
    }
    if (state.settings) {
      const before = { ...look }
      Object.assign(look, state.settings)
      if (before.starDensity !== look.starDensity && ready) {
        placeStars()
      }
      if (before.planet !== look.planet && ready) {
        placePlanet()
      }
    }
  } catch {
    // no file yet, or caught mid-write: the next read sees it
  }
}
setInterval(readState, 500)
readState()

// Real pixels per unit of the theme's 1600 x 1000 scene: its stars come out the same size on every monitor.
const K = 1.6
// Real pixels per unit of the nebula's noise: the height of a 1440p screen, as the theme shows it there.
const REF = 1440
// Real pixels per point of the theme's shooting star and dust.
const PT = 1.25

const canvas = document.getElementById('gl')

// The host script finds each monitor's window by this title's number; the rest of it
// says what the page sees, for its log.
// "drawn" once the first frame is out: the host keeps the window out of sight until then.
let frames = 0
const describe = () => {
  document.title = `Cosmos Wallpaper ${N} [${innerWidth}x${innerHeight} css, dpr ${devicePixelRatio}, canvas ${canvas.width}x${canvas.height}${frames > 0 ? ', drawn' : ''}]`
}
// Right away: Edge starts hidden, and a hidden page may not lay itself out until shown.
document.title = `Cosmos Wallpaper ${N}`

// The optional ringed planet, the theme's own, in the top right of the main monitor
// (the one at 0, 0), when the window shows it.
const planet = document.getElementById('planet')
function placePlanet() {
  const main = view.monitors.find(m => m.x === 0 && m.y === 0)
  if (!look.planet || main === undefined) {
    planet.removeAttribute('src')
    return
  }
  const dpr = devicePixelRatio || 1
  Object.assign(planet.style, {
    left: `${(main.x - view.x) / dpr}px`,
    top: `${(main.y - view.y) / dpr}px`,
    width: `${main.w / dpr}px`,
    height: `${main.h / dpr}px`,
  })
  planet.src = 'planet.svg'
}

// ---- Stars: where they are ------------------------------------------------------
// The theme's recipe, spread over the whole desktop: the plane is cut into cells, each
// seeded by where it is, so every window makes the same stars for the same place and
// no pattern repeats. The theme puts 560 stars on about 1680 x 1024 units, and 4
// bright ones on 1600 x 1000.
const CELL = 200
const GLINT_CELL = 600
const GLINT_CHANCE = 0.9
const COLORS = [
  [1, 0.851, 0.722], // #ffd9b8
  [0.875, 0.91, 1], // #dfe8ff
  [1, 1, 1],
]

const cellRandom = (cx, cy, salt) => {
  let seed = (Math.imul(cx, 73856093) ^ Math.imul(cy, 19349663) ^ Math.imul(salt, 83492791) ^ 20261129) >>> 0
  return () => ((seed = (seed * 1664525 + 1013904223) >>> 0) / 4294967296)
}

// Stars for a window covering (px, py, pw, ph) real pixels of the desktop, as
// [x, y, r, red, green, blue, opacity, layer, twinkle group] in scene units; and the
// bright ones as [x, y, scale, twinkle group].
function makeStars(px, py, pw, ph) {
  const x0 = px / K
  const y0 = py / K
  const w = pw / K
  const h = ph / K
  // the layers drift up to 36 units, so stars come from a little past each edge
  const M = 40
  const stars = []
  for (let cy = Math.floor((y0 - M) / CELL); cy <= Math.floor((y0 + h + M) / CELL); cy++) {
    for (let cx = Math.floor((x0 - M) / CELL); cx <= Math.floor((x0 + w + M) / CELL); cx++) {
      const rnd = cellRandom(cx, cy, 1)
      // the theme's 9 to 17 a cell, times the density chosen in the settings
      const count = Math.round((9 + Math.floor(rnd() * 9)) * look.starDensity)
      for (let i = 0; i < count; i++) {
        const x = cx * CELL + rnd() * CELL
        const y = cy * CELL + rnd() * CELL
        const m = rnd()
        const r = m > 0.985 ? 1.3 : m > 0.9 ? 0.95 : m > 0.6 ? 0.7 : 0.55
        const o = 0.35 + rnd() * 0.55
        const c = rnd() > 0.85 ? 0 : rnd() > 0.5 ? 1 : 2
        const g = rnd()
        const group = g < 0.08 ? 1 : g < 0.16 ? 2 : 0
        stars.push(x, y, r, ...COLORS[c], o, r >= 0.95 ? 1 : 0, group)
      }
    }
  }
  const glints = []
  for (let cy = Math.floor((y0 - 60) / GLINT_CELL); cy <= Math.floor((y0 + h + 60) / GLINT_CELL); cy++) {
    for (let cx = Math.floor((x0 - 60) / GLINT_CELL); cx <= Math.floor((x0 + w + 60) / GLINT_CELL); cx++) {
      const rnd = cellRandom(cx, cy, 2)
      if (rnd() >= GLINT_CHANCE) {
        continue
      }
      const x = Math.round(cx * GLINT_CELL + 60 + rnd() * (GLINT_CELL - 120))
      const y = Math.round(cy * GLINT_CELL + 60 + rnd() * (GLINT_CELL - 120))
      const s = [1, 0.75, 0.6, 0.5][Math.floor(rnd() * 4)]
      const group = Math.floor(rnd() * 3)
      glints.push(x, y, s, group)
    }
  }
  return { stars: new Float32Array(stars), glints: new Float32Array(glints) }
}

// ---- Stars: how they move ------------------------------------------------------
// The theme's CSS animations, worked out here once a frame: two layers drifting to and
// fro, and twinkle groups that dim to 45% and back.
const ease = x => x * x * (3 - 2 * x)
const twinkle = (t, period, delay) => {
  if (t < delay) {
    return 1
  }
  const p = ((t - delay) / period) % 1
  return p < 0.5 ? 1 - 0.55 * ease(p * 2) : 0.45 + 0.55 * ease((p - 0.5) * 2)
}
const drift = (t, period, ax, ay) => {
  const c = t / period
  const k = Math.floor(c)
  const f = k % 2 === 0 ? c - k : 1 - (c - k)
  const e = 2 * ease(f) - 1
  return [e * ax, e * ay]
}

// ---- GPU ------------------------------------------------------------------------
const gl = canvas.getContext('webgl2', {
  alpha: false,
  premultipliedAlpha: true,
  antialias: false,
  depth: false,
  stencil: false,
})

// A lost GPU context (a driver update, a reset) comes back with a reload.
canvas.addEventListener('webglcontextlost', e => {
  e.preventDefault()
  setTimeout(() => location.reload(), 2000)
})

const COMMON = `#version 300 es
precision highp float;
uniform vec2 origin;  // this window's bottom-left corner on the whole desktop, real pixels, y up
float hash(vec2 p){ vec3 p3 = fract(vec3(p.xyx) * 0.1031); p3 += dot(p3, p3.yzx + 33.33); return fract((p3.x + p3.y) * p3.z); }
float noise(vec2 p){ vec2 i = floor(p); vec2 f = fract(p); vec2 u = f*f*(3.-2.*f);
  float a = hash(i), b = hash(i+vec2(1,0)), c = hash(i+vec2(0,1)), d = hash(i+vec2(1,1));
  return mix(mix(a,b,u.x), mix(c,d,u.x), u.y); }
float fbm(vec2 p){ float v = 0., amp = .5; vec2 q = p;
  for (int i = 0; i < 6; i++){ v += amp*noise(q); q = vec2(q.x*1.6 - q.y*1.2, q.x*1.2 + q.y*1.6)*1.07 + 3.1; amp *= .5; }
  return v; }
vec3 wheel(float h){ vec3 c = .5 + .5*cos(6.2832*(h + vec3(0., .33, .67))); return c*c; }
const float REF = ${REF.toFixed(1)};
const float PT = ${PT.toFixed(2)};
`

const QUAD_VS = `#version 300 es
in vec2 p; void main(){ gl_Position = vec4(p, 0., 1.); }`

// Where a scene point lands, for the star passes: the window's top-left corner in
// scene units, its size in scene units, and real pixels per unit.
const STAR_COMMON = `#version 300 es
precision highp float;
uniform vec2 corner;
uniform vec2 view;
uniform float K;
uniform vec2 drift[2];
uniform float twinkle[6];
vec4 place(vec2 p){ vec2 rel = (p - corner) / view; return vec4(rel.x*2. - 1., 1. - rel.y*2., 0., 1.); }
`

// Tiny stars: one sharp round dot each, its edge smoothed over one pixel.
const STAR_VS = STAR_COMMON + `
in vec2 aPos; in float aR; in vec3 aColor; in float aAlpha; in float aLayer; in float aGroup;
out vec3 vColor; out float vAlpha; out float vRadius; out float vSize;
void main(){
  gl_Position = place(aPos + drift[int(aLayer)]);
  vRadius = aR * K;
  vSize = ceil(vRadius*2. + 3.);
  gl_PointSize = vSize;
  vColor = aColor;
  vAlpha = aAlpha * twinkle[int(aGroup)];
}`
const STAR_FS = `#version 300 es
precision highp float;
in vec3 vColor; in float vAlpha; in float vRadius; in float vSize;
out vec4 o;
void main(){
  float d = length((gl_PointCoord - .5) * vSize);
  float a = clamp(vRadius - d + .5, 0., 1.) * vAlpha;
  o = vec4(vColor * a, a);
}`

// Bright stars: a faint halo, two thin spikes fading to their tips, a small core,
// as the theme's SVG draws them (its gradients, stop by stop).
const GLINT_VS = STAR_COMMON + `
in vec2 aPos; in float aScale; in float aGroup;
out float vScale; out float vSize; out float vTwinkle;
void main(){
  gl_Position = place(aPos + drift[1]);
  vScale = aScale * K;
  vSize = ceil(2.*16.*vScale + 4.);
  gl_PointSize = vSize;
  vTwinkle = twinkle[3 + int(aGroup)];
}`
const GLINT_FS = `#version 300 es
precision highp float;
in float vScale; in float vSize; in float vTwinkle;
out vec4 o;
// a gradient's three stops, color and opacity apart, as SVG blends them
vec4 stops(float d, vec4 a, float at, vec4 b, vec4 c){
  vec4 s = d < at ? mix(a, b, d/at) : mix(b, c, clamp((d - at)/(1. - at), 0., 1.));
  return vec4(s.rgb * s.a, s.a);
}
vec4 over(vec4 top, vec4 under){ return top + under*(1. - top.a); }
void main(){
  vec2 px = (gl_PointCoord - .5) * vSize;
  vec2 u = px / vScale;
  vec4 c = stops(length(u)/8., vec4(1., 1., 1., .9), .2, vec4(.737, .816, 1., .3), vec4(.737, .816, 1., 0.)) * .55;
  vec4 spikeA = vec4(1., 1., 1., .85), spikeB = vec4(.859, .902, 1., .35), spikeC = vec4(.737, .816, 1., 0.);
  float h = length(u / vec2(16., .8));
  float v = length(u / vec2(.8, 16.));
  if (h < 1.) c = over(stops(h, spikeA, .3, spikeB, spikeC), c);
  if (v < 1.) c = over(stops(v, spikeA, .3, spikeB, spikeC), c);
  float core = clamp(1.5*vScale - length(px) + .5, 0., 1.);
  c = over(vec4(core), c);
  o = c * vTwinkle;
}`

// The slow, broad part of the nebula (how it curls, where it is, which color
// region), at an eighth of the resolution, in 16-bit floats.
const FLOW_FS = COMMON + `
uniform vec2 res;    // this buffer
uniform vec2 full;   // the window, real pixels
uniform float drift;
out vec4 o;
void main(){
  vec2 uv = (origin + gl_FragCoord.xy / res * full) / REF;
  float tt = drift;
  vec2 q = uv * 1.3;
  vec2 w = vec2(fbm(q + vec2(tt, -tt*.7)), fbm(q + vec2(5.2 - tt*.5, 1.3 + tt*.4)));
  float mask = smoothstep(.45, .78, fbm(uv*.8 + w*.6 + vec2(-tt*.3, 2.)));
  float region = fbm(uv*.5 + 11.);
  o = vec4(w, mask, region);
}`

// The fine part: the glowing body of the gas, its thin bright filaments, the
// shooting star; out as a premultiplied veil over the stars.
const SKY_FS = COMMON + `
uniform vec2 res;
uniform sampler2D flow;
uniform float hue;
uniform float streakK;
uniform float streakT;
uniform vec4 desk;   // the whole desktop: left, bottom (y up), width, height, real pixels
uniform vec4 mons[4]; // the monitors shown, in this window's pixels: left, bottom, right, top
uniform float monLevel[4]; // how much gas each shows: 0 while paused, easing back to 1
uniform int monCount;
uniform float bright;  // the gas's light, from the settings
uniform float scale;   // window pixels per pixel drawn here: 2 for the half-resolution nebula
out vec4 o;
void main(){
  vec2 px = gl_FragCoord.xy * scale;
  // no gas where no monitor shows it (between monitors of different sizes) or where a
  // monitor is paused
  float shown = 0.;
  for (int i = 0; i < 4; i++) {
    if (i < monCount && all(greaterThanEqual(px, mons[i].xy)) && all(lessThan(px, mons[i].zw))) shown = monLevel[i];
  }
  if (shown <= 0.) { o = vec4(0.); return; }
  vec2 tc = px / res;
  vec4 fl = texture(flow, tc);
  vec2 gp = origin + px;
  vec2 uv = gp / REF;
  vec3 col = vec3(0.);
  float mask = fl.z;
  if (mask >= .004) {
    vec2 w = fl.xy;
    vec2 q = uv * 1.3;
    float body = smoothstep(.4, .95, fbm(q*1.7 + w*2.2)) * mask;
    float ridge = 1. - abs(2.*fbm(q*2.3 + w*3. + 7.1) - 1.);
    float r2 = ridge*ridge;
    float fil = r2*r2*r2*mask;
    float hueA = hue + fl.w*1.4;
    float hueB = hueA + .2 + .3*w.y;
    vec3 A = wheel(hueA), B = wheel(hueB);
    col = mix(A, B, .35) * body * .22;
    col += mix(A, B, smoothstep(.45, .75, w.x)) * fil * .75;
    col += vec3(fil*fil*.18);
    col *= bright;
  }
  // a rare shooting star, one a slot (fourteen seconds, or more if set rarer), thin and
  // quick, somewhere on the desktop
  if (streakT < .7) {
    float k = streakK;
    vec2 start = (desk.xy + vec2(hash(vec2(k, 3.1)) * desk.z, desk.w * (.45 + .5*hash(vec2(k, 8.7))))) / PT;
    vec2 dir = vec2(-.92, -.38);
    vec2 head = start + dir*streakT*900.;
    vec2 rel = gp / PT - head;
    float along = clamp(dot(rel, -dir), 0., 140.);
    float off = length(rel + dir*along);
    col += vec3(.9, .95, 1.) * exp(-off*off*1.4) * (1. - along/140.) * smoothstep(.7, .45, streakT) * .7;
  }
  col *= shown;
  // a grain too faint to see, only where there is gas, to hide steps in its darkest tones
  float lum = max(col.r, max(col.g, col.b));
  float grain = fract(dot(floor(gl_FragCoord.xy), vec2(.7548777, .5698403))) - .5;
  col = max(col + (grain/255.) * smoothstep(0., .03, lum), vec3(0.));
  float a = clamp(max(col.r, max(col.g, col.b)), 0., 1.);
  o = vec4(min(col, vec3(a)), a);
}`

// Space dust: sparse faint points that drift, a different scatter on each monitor.
const DUST_VS = COMMON + `
uniform float t;
uniform float seed;
out vec2 va;
void main(){
  float i = float(gl_VertexID);
  float h1 = hash(vec2(i, 1.3 + seed)), h2 = hash(vec2(i, 7.9 + seed)), h3 = hash(vec2(i, 4.2 + seed));
  float speed = .003 + .008*h3;
  vec2 p = fract(vec2(h1 + t*speed, h2 + t*speed*.35 + .02*sin(t*.2 + h1*30.)));
  gl_Position = vec4(p*2. - 1., 0., 1.);
  gl_PointSize = (1.5 + 2.*h3*h3) * PT;
  va = vec2((.2 + .6*h3*h3) * (.6 + .4*sin(t*(.3 + h2) + h1*50.)), h2);
}`
const DUST_FS = `#version 300 es
precision highp float;
uniform float fade;  // 0 to 1 as the page starts
in vec2 va;
out vec4 o;
void main(){
  float d = length(gl_PointCoord - .5) * 2.;
  float alpha = clamp(1. - d, 0., 1.) * va.x * .35 * fade;
  vec3 tint = mix(vec3(.6, .72, 1.), vec3(.8, .7, 1.), va.y);
  o = vec4(tint*alpha, alpha);
}`
const DUST_COUNT = 120

function program(vsSrc, fsSrc, attributes) {
  const make = (type, src) => {
    const s = gl.createShader(type)
    gl.shaderSource(s, src)
    gl.compileShader(s)
    if (!gl.getShaderParameter(s, gl.COMPILE_STATUS)) {
      throw new Error(gl.getShaderInfoLog(s))
    }
    return s
  }
  const p = gl.createProgram()
  gl.attachShader(p, make(gl.VERTEX_SHADER, vsSrc))
  gl.attachShader(p, make(gl.FRAGMENT_SHADER, fsSrc))
  attributes.forEach((name, i) => gl.bindAttribLocation(p, i, name))
  gl.linkProgram(p)
  if (!gl.getProgramParameter(p, gl.LINK_STATUS)) {
    throw new Error(gl.getProgramInfoLog(p))
  }
  const u = {}
  const n = gl.getProgramParameter(p, gl.ACTIVE_UNIFORMS)
  for (let i = 0; i < n; i++) {
    const name = gl.getActiveUniform(p, i).name
    u[name.replace('[0]', '')] = gl.getUniformLocation(p, name)
  }
  return { p, u }
}

const flowProg = program(QUAD_VS, FLOW_FS, ['p'])
const skyProg = program(QUAD_VS, SKY_FS, ['p'])
const dustProg = program(DUST_VS, DUST_FS, [])
const STAR_ATTRS = ['aPos', 'aR', 'aColor', 'aAlpha', 'aLayer', 'aGroup']
const starProg = program(STAR_VS, STAR_FS, STAR_ATTRS)
const GLINT_ATTRS = ['aPos', 'aScale', 'aGroup']
const glintProg = program(GLINT_VS, GLINT_FS, GLINT_ATTRS)

const quad = gl.createVertexArray()
gl.bindVertexArray(quad)
gl.bindBuffer(gl.ARRAY_BUFFER, gl.createBuffer())
gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 1, -1, -1, 1, 1, 1]), gl.STATIC_DRAW)
gl.enableVertexAttribArray(0)
gl.vertexAttribPointer(0, 2, gl.FLOAT, false, 0, 0)
const empty = gl.createVertexArray()

// A vertex array for interleaved floats, attribute widths in order.
function interleaved(widths) {
  const vao = gl.createVertexArray()
  const buf = gl.createBuffer()
  gl.bindVertexArray(vao)
  gl.bindBuffer(gl.ARRAY_BUFFER, buf)
  const stride = widths.reduce((a, b) => a + b, 0) * 4
  let offset = 0
  widths.forEach((width, i) => {
    gl.enableVertexAttribArray(i)
    gl.vertexAttribPointer(i, width, gl.FLOAT, false, stride, offset)
    offset += width * 4
  })
  gl.bindVertexArray(null)
  return { vao, buf, floats: stride / 4, count: 0 }
}
const starArray = interleaved([2, 1, 3, 1, 1, 1])
const glintArray = interleaved([2, 1, 1])

function fill(array, data) {
  gl.bindBuffer(gl.ARRAY_BUFFER, array.buf)
  gl.bufferData(gl.ARRAY_BUFFER, data, gl.STATIC_DRAW)
  array.count = data.length / array.floats
}

// The nebula at half resolution, when the settings ask: drawn here, then laid over the stars.
const COMPOSITE_FS = `#version 300 es
precision highp float;
uniform sampler2D neb;
uniform vec2 res;
out vec4 o;
void main(){ o = texture(neb, gl_FragCoord.xy / res); }`
const compositeProg = program(QUAD_VS, COMPOSITE_FS, ['p'])

// 16-bit floats where the GPU can render to them, else 8 bits.
const float16 = gl.getExtension('EXT_color_buffer_float') !== null
const flowTex = gl.createTexture()
const flowFbo = gl.createFramebuffer()
let flowW = 1
let flowH = 1
const nebTex = gl.createTexture()
const nebFbo = gl.createFramebuffer()
let nebW = 1
let nebH = 1

function sizeTarget(tex, fbo, w, h) {
  gl.bindTexture(gl.TEXTURE_2D, tex)
  if (float16) {
    gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA16F, w, h, 0, gl.RGBA, gl.HALF_FLOAT, null)
  } else {
    gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA8, w, h, 0, gl.RGBA, gl.UNSIGNED_BYTE, null)
  }
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR)
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.LINEAR)
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE)
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE)
  gl.bindFramebuffer(gl.FRAMEBUFFER, fbo)
  gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.TEXTURE_2D, tex, 0)
  gl.bindFramebuffer(gl.FRAMEBUFFER, null)
}

// The canvas takes the window's exact size in real pixels, so nothing gets resampled.
function resize(devW, devH) {
  canvas.width = Math.max(1, devW)
  canvas.height = Math.max(1, devH)
  flowW = Math.max(1, Math.round(canvas.width / 8))
  flowH = Math.max(1, Math.round(canvas.height / 8))
  sizeTarget(flowTex, flowFbo, flowW, flowH)
  nebW = Math.max(1, Math.ceil(canvas.width / 2))
  nebH = Math.max(1, Math.ceil(canvas.height / 2))
  sizeTarget(nebTex, nebFbo, nebW, nebH)
  placeView(canvas.width, canvas.height)
  placeStars()
  placePlanet()
  describe()
}

function placeStars() {
  const { stars, glints } = makeStars(view.x, view.y, canvas.width, canvas.height)
  fill(starArray, stars)
  fill(glintArray, glints)
}

// still=1: the app's still picture for Windows' own wallpaper, shown until this page
// starts: the stars alone over the whole desktop, exactly where the live sky starts
// them. It goes into the page as a PNG data URL, for the app to read and save.
const STILL = q.get('still') === '1'

let ready = false
if (!STILL) {
  new ResizeObserver(entries => {
    const e = entries[0]
    const box = e.devicePixelContentBoxSize && e.devicePixelContentBoxSize[0]
    const devW = box ? box.inlineSize : Math.round(e.contentRect.width * devicePixelRatio)
    const devH = box ? box.blockSize : Math.round(e.contentRect.height * devicePixelRatio)
    resize(devW, devH)
    ready = true
  }).observe(canvas)
}

// Every star where it starts: both layers at the middle of their drift, every
// twinkle group at full light.
const START_DRIFT = [0, 0, 0, 0]
const START_TWINKLE = [1, 1, 1, 1, 1, 1]

function drawStars(W, H, drifts, groups) {
  for (const [prog, array] of [
    [starProg, starArray],
    [glintProg, glintArray],
  ]) {
    gl.useProgram(prog.p)
    gl.uniform2f(prog.u.corner, view.x / K, view.y / K)
    gl.uniform2f(prog.u.view, W / K, H / K)
    gl.uniform1f(prog.u.K, K)
    gl.uniform2fv(prog.u.drift, drifts)
    gl.uniform1fv(prog.u.twinkle, groups)
    gl.bindVertexArray(array.vao)
    gl.drawArrays(gl.POINTS, 0, array.count)
  }
}

function drawStill() {
  const W = DESK.w
  const H = DESK.h
  canvas.width = W
  canvas.height = H
  view.x = DESK.x
  view.y = DESK.y
  view.monitors = MONITORS
  placeStars()
  gl.viewport(0, 0, W, H)
  gl.clearColor(0, 0, 0, 1)
  gl.clear(gl.COLOR_BUFFER_BIT)
  gl.enable(gl.BLEND)
  gl.blendFunc(gl.ONE, gl.ONE_MINUS_SRC_ALPHA)
  drawStars(W, H, START_DRIFT, START_TWINKLE)
  const out = document.createElement('pre')
  out.id = 'png'
  out.textContent = canvas.toDataURL('image/png')
  document.body.appendChild(out)
  document.title = `Cosmos Wallpaper still ${W}x${H}`
}

// The clocks. The colors, the drift of the gas and of the stars, and the dust each run
// on a clock of their own, stepped every frame at the speed the settings ask, so a
// change of speed carries on smoothly from where things are. The gas starts from the
// computer's own time; the stars from the still picture's pose. Values that would grow
// without end wrap around now and then.
const PERIOD = 86380
const startSeconds = Date.now() / 1000
const clock = {
  hue: (startSeconds / 70) % 1,
  drift: (startSeconds % PERIOD) * 0.008 % 4000,
  stars: 0,
  dust: startSeconds % PERIOD,
}
let lastSeconds = 0

function draw(at) {
  const s = at === undefined ? Date.now() / 1000 : at
  const dt = lastSeconds ? Math.min(0.25, Math.max(0, s - lastSeconds)) : 0
  lastSeconds = s
  const motion = Math.max(0, Number(look.motion) || 0)
  clock.hue = (clock.hue + dt / Math.max(5, Number(look.colorCycle) || 70)) % 1
  clock.drift = (clock.drift + dt * 0.008 * motion) % 4000
  clock.stars += dt * motion
  clock.dust = (clock.dust + dt * motion) % PERIOD
  const fps = Number(look.fps) || 30

  const W = canvas.width
  const H = canvas.height
  const deskX = DESK.w > 0 ? DESK.x : view.x
  const deskY = DESK.h > 0 ? DESK.y : view.y
  const deskW = DESK.w > 0 ? DESK.w : W
  const deskH = DESK.h > 0 ? DESK.h : H
  const originX = view.x
  const originY = -(view.y + H)
  // the monitors shown, in this window's pixels, bottom up
  const mons = new Float32Array(16)
  const levels = new Float32Array(4)
  view.monitors.slice(0, 4).forEach((m, i) => {
    const left = m.x - view.x
    const bottom = view.y + H - (m.y + m.h)
    mons.set([left, bottom, left + m.w, bottom + m.h], i * 4)
    // paused: gone at once (nothing shows it then); free again, or at the start, the
    // gas comes in over a second and a half
    const k = MONITORS.indexOf(m)
    const target = k >= 0 && pausedNow[k] ? 0 : 1
    const now = level.has(m) ? level.get(m) : 0
    const next = target === 0 ? 0 : Math.min(1, now + 1 / (fps * 1.5))
    level.set(m, next)
    levels[i] = next
  })

  gl.bindFramebuffer(gl.FRAMEBUFFER, flowFbo)
  gl.disable(gl.BLEND)
  gl.viewport(0, 0, flowW, flowH)
  gl.bindVertexArray(quad)
  gl.useProgram(flowProg.p)
  gl.uniform2f(flowProg.u.origin, originX, originY)
  gl.uniform2f(flowProg.u.res, flowW, flowH)
  gl.uniform2f(flowProg.u.full, W, H)
  gl.uniform1f(flowProg.u.drift, clock.drift)
  gl.drawArrays(gl.TRIANGLE_STRIP, 0, 4)

  gl.bindFramebuffer(gl.FRAMEBUFFER, null)
  gl.viewport(0, 0, W, H)
  gl.clearColor(0, 0, 0, 1)
  gl.clear(gl.COLOR_BUFFER_BIT)
  gl.enable(gl.BLEND)
  gl.blendFunc(gl.ONE, gl.ONE_MINUS_SRC_ALPHA)

  // the stars, then the nebula as a veil over them, then the dust added on top. The
  // stars drift from the middle of their sweep, and twinkle from full light, as the
  // still picture shows them.
  const a = s - BORN
  const far = drift(clock.stars + 90, 180, 14, 4)
  const near = drift(clock.stars + 65, 130, 36, 10)
  const groups = [1, twinkle(a, 9, 0), twinkle(a, 14, 4), twinkle(a, 11, 0), twinkle(a, 16, 5), twinkle(a, 13, 8)]
  drawStars(W, H, [...far, ...near], groups)

  // one shooting star a slot: every 14 s, every 42 s when rare, none when off
  const slot = look.shootingStars === 'rare' ? 42 : 14
  const half = look.halfNebula === true
  gl.bindVertexArray(quad)
  gl.useProgram(skyProg.p)
  gl.uniform2f(skyProg.u.origin, originX, originY)
  gl.uniform2f(skyProg.u.res, W, H)
  gl.uniform1f(skyProg.u.hue, clock.hue)
  gl.uniform1f(skyProg.u.streakK, Math.floor(s / slot) % 100000)
  gl.uniform1f(skyProg.u.streakT, look.shootingStars === 'off' ? 99 : s % slot)
  gl.uniform4f(skyProg.u.desk, deskX, -(deskY + deskH), deskW, deskH)
  gl.uniform4fv(skyProg.u.mons, mons)
  gl.uniform1fv(skyProg.u.monLevel, levels)
  gl.uniform1i(skyProg.u.monCount, Math.min(view.monitors.length, 4))
  gl.uniform1f(skyProg.u.bright, Math.max(0, Number(look.brightness) || 0))
  gl.uniform1f(skyProg.u.scale, half ? 2 : 1)
  gl.activeTexture(gl.TEXTURE0)
  gl.bindTexture(gl.TEXTURE_2D, flowTex)
  gl.uniform1i(skyProg.u.flow, 0)
  if (half) {
    gl.bindFramebuffer(gl.FRAMEBUFFER, nebFbo)
    gl.viewport(0, 0, nebW, nebH)
    gl.disable(gl.BLEND)
    gl.drawArrays(gl.TRIANGLE_STRIP, 0, 4)
    gl.bindFramebuffer(gl.FRAMEBUFFER, null)
    gl.viewport(0, 0, W, H)
    gl.enable(gl.BLEND)
    gl.useProgram(compositeProg.p)
    gl.bindTexture(gl.TEXTURE_2D, nebTex)
    gl.uniform1i(compositeProg.u.neb, 0)
    gl.uniform2f(compositeProg.u.res, nebW * 2, nebH * 2)
  }
  gl.drawArrays(gl.TRIANGLE_STRIP, 0, 4)

  if (look.dust !== false) {
    gl.blendFunc(gl.ONE, gl.ONE)
    gl.bindVertexArray(empty)
    gl.useProgram(dustProg.p)
    gl.uniform1f(dustProg.u.t, clock.dust)
    gl.uniform1f(dustProg.u.seed, N * 17)
    gl.uniform1f(dustProg.u.fade, Math.min(1, a / 1.5))
    // the same sparse dust on every monitor shown: more specks for a window over more
    gl.drawArrays(gl.POINTS, 0, DUST_COUNT * Math.max(1, Math.min(view.monitors.length, 4)))
  }
}

// Frames from a timer at the rate the settings ask, not the screen's refresh: nothing
// wakes the page more often than it draws. A hidden window (paused by the app) draws
// nothing. The stars' own clock starts with the first frame drawn.
let BORN = 0
function tick() {
  setTimeout(tick, 1000 / (Number(look.fps) || 30))
  if (ready && !document.hidden) {
    if (frames === 0) {
      BORN = Date.now() / 1000
    }
    draw()
    frames++
    if (frames === 1) {
      describe()
    }
  }
  if (q.get('debug') === '1') {
    document.title = `debug frames=${frames} hidden=${document.hidden} ready=${ready} err=${gl.getError()} stars=${starArray.count} glints=${glintArray.count}`
  }
}
// demo=1&at=<seconds>[&frames=n&step=s][&wx=&wy=&ww=&wh=]: whole frames of the live sky
// (stars, gas, dust, a shooting star when its slot comes) at chosen moments, as PNG data
// URLs in the page, for the README's pictures (tools/make-art.ps1). Over the whole
// desktop, or over the part of it given by wx, wy, ww, wh: headless Edge hangs on
// canvases much over 2 million pixels, so a big desktop is drawn a piece at a time.
function drawDemo() {
  const W = num('ww', DESK.w)
  const H = num('wh', DESK.h)
  canvas.width = W
  canvas.height = H
  flowW = Math.max(1, Math.round(W / 8))
  flowH = Math.max(1, Math.round(H / 8))
  sizeTarget(flowTex, flowFbo, flowW, flowH)
  nebW = Math.max(1, Math.ceil(W / 2))
  nebH = Math.max(1, Math.ceil(H / 2))
  sizeTarget(nebTex, nebFbo, nebW, nebH)
  view.x = num('wx', DESK.x)
  view.y = num('wy', DESK.y)
  view.monitors = MONITORS
  placeStars()
  MONITORS.forEach(m => level.set(m, 1))
  const start = num('at', 1000)
  const count = num('frames', 1)
  const step = num('step', 1)
  // the moment the stars' drift counts from (t0), so frames drawn by separate pages
  // carry on from each other
  const t0 = num('t0', start)
  for (let i = 0; i < count; i++) {
    const s = start + i * step
    clock.hue = (s / (Number(look.colorCycle) || 70)) % 1
    clock.drift = s * 0.008
    clock.stars = s - t0
    clock.dust = s
    BORN = t0 - 30
    lastSeconds = s
    draw(s)
    const out = document.createElement('pre')
    out.className = 'png'
    out.textContent = canvas.toDataURL('image/png')
    document.body.appendChild(out)
  }
  document.title = `Cosmos Wallpaper demo ${W}x${H} x${count}`
}

if (STILL) {
  drawStill()
} else if (q.get('demo') === '1') {
  drawDemo()
} else {
  tick()
}
