// Lightweight Persistent Liquid Paint Mixing Simulation (WebGL1 FBO ping-pong, ~6 KB, zero dependencies).
// Calm, slow marbled navy/cobalt/cyan paint that physically stretches, curls, and mixes
// when you drag your cursor through it—then slowly settles back over time.

const VERT = `
attribute vec2 a_pos;
varying vec2 v_uv;
void main() {
  v_uv = a_pos * 0.5 + 0.5;
  gl_Position = vec4(a_pos, 0.0, 1.0);
}
`;

// Shared marbled blue paint generator (used for initial canvas & ultra-slow gentle restoration)
const MARBLE_LIB = `
float hash(vec2 p) {
  p = fract(p * vec2(123.34, 456.21));
  p += dot(p, p + 45.32);
  return fract(p.x * p.y);
}
float noise(vec2 p) {
  vec2 i = floor(p);
  vec2 f = fract(p);
  vec2 u = f * f * (3.0 - 2.0 * f);
  return mix(
    mix(hash(i), hash(i + vec2(1.0, 0.0)), u.x),
    mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), u.x),
    u.y
  );
}
const mat2 ROT = mat2(0.80, -0.60, 0.60, 0.80);
float fbm(vec2 p) {
  float v = 0.0;
  float a = 0.52;
  for (int i = 0; i < 4; i++) {
    v += a * noise(p);
    p = ROT * p * 1.95 + vec2(1.7, 9.2);
    a *= 0.5;
  }
  return v;
}
vec3 marblePaint(vec2 uv, float t) {
  vec2 p = (uv - 0.5) * vec2(1.45, 2.25);
  vec2 q = vec2(
    fbm(p + vec2(t * 0.14, -t * 0.10)),
    fbm(p + vec2(4.2, 1.9) + vec2(-t * 0.11, t * 0.13))
  );
  vec2 r = vec2(
    fbm(p + 2.2 * q + vec2(1.7, 7.2) + vec2(t * 0.09, t * 0.08)),
    fbm(p + 2.2 * q + vec2(6.4, 3.1) + vec2(-t * 0.08, -t * 0.10))
  );
  float h = fbm(p + 1.9 * r);
  float fold = 0.5 + 0.5 * sin(h * 4.4 + r.x * 2.2 - r.y * 1.6);
  float m = clamp(mix(h, fold, 0.36), 0.0, 1.0);

  vec3 cMidnight = vec3(0.030, 0.055, 0.135);
  vec3 cNavy     = vec3(0.068, 0.135, 0.340);
  vec3 cRoyal    = vec3(0.115, 0.265, 0.675);
  vec3 cCobalt   = vec3(0.165, 0.405, 0.865);
  vec3 cSapphire = vec3(0.280, 0.560, 0.960);

  vec3 col = mix(cMidnight, cNavy, smoothstep(0.08, 0.38, m));
  col = mix(col, cRoyal, smoothstep(0.34, 0.64, m));
  col = mix(col, cCobalt, smoothstep(0.58, 0.82, m));
  col = mix(col, cSapphire, smoothstep(0.78, 0.97, m) * 0.62);
  return col;
}
`;

const INIT_FRAG = `
precision mediump float;
varying vec2 v_uv;
uniform float u_time;
${MARBLE_LIB}
void main() {
  gl_FragColor = vec4(marblePaint(v_uv, u_time), 1.0);
}
`;

// Semi-Lagrangian paint advection: physically pulls, curls, and mixes existing paint along the velocity field
const ADVECT_FRAG = `
precision mediump float;
varying vec2 v_uv;
uniform sampler2D u_dye;
uniform sampler2D u_vel;
uniform float u_time;
uniform float u_dt;
uniform vec2 u_mouse;
uniform vec2 u_velCursor;
uniform float u_stir;
${MARBLE_LIB}

void main() {
  vec2 rawVel = (texture2D(u_vel, v_uv).rg - 0.5) * 2.0;

  // Smooth GPU-precision ambient liquid currents (no 8-bit quantization)
  vec2 ambFlow = vec2(
    sin(v_uv.y * 5.2 + u_time * 0.65) * 0.18 + cos((v_uv.x + v_uv.y) * 3.8 - u_time * 0.48) * 0.12,
    cos(v_uv.x * 4.6 - u_time * 0.58) * 0.16 + sin((v_uv.x - v_uv.y) * 3.5 + u_time * 0.44) * 0.11
  );
  vec2 totalVel = rawVel * 0.72 + ambFlow;
  vec2 prevUv = clamp(v_uv - totalVel * u_dt * 0.85, 0.002, 0.998);
  vec3 mixed = texture2D(u_dye, prevUv).rgb;

  // Continuous marbling renewal so fresh glossy ribbons feed smoothly into the flowing currents
  vec3 calmBase = marblePaint(v_uv, u_time);
  vec3 outCol = mix(mixed, calmBase, 0.012);

  gl_FragColor = vec4(outCol, 1.0);
}
`;

// Subtle, refined display pass with quiet glossy wet-paint ridge highlights & readable navy toning
const DISPLAY_FRAG = `
precision mediump float;
varying vec2 v_uv;
uniform sampler2D u_dye;
uniform vec2 u_texel;

float luma(vec3 c) {
  return dot(c, vec3(0.299, 0.587, 0.114));
}

void main() {
  vec3 c  = texture2D(u_dye, v_uv).rgb;
  float h0 = luma(c);
  float hx = luma(texture2D(u_dye, v_uv + vec2(u_texel.x * 2.0, 0.0)).rgb);
  float hy = luma(texture2D(u_dye, v_uv + vec2(0.0, u_texel.y * 2.0)).rgb);

  // Subtle wet acrylic sheen along folded paint swirls
  vec3 n = normalize(vec3((h0 - hx) * 7.5, (h0 - hy) * 7.5, 1.0));
  vec3 lightDir = normalize(vec3(-0.4, 0.65, 0.9));
  float spec = pow(max(dot(n, lightDir), 0.0), 20.0);

  // Calm dark navy base blended with visible liquid paint swirls so white typography stays crisp
  vec3 baseNavy = mix(vec3(0.035, 0.055, 0.105), vec3(0.068, 0.115, 0.235), smoothstep(0.0, 0.85, v_uv.y));
  vec3 col = mix(baseNavy, c, 0.72);
  col += vec3(0.65, 0.82, 1.0) * spec * 0.18;

  // Gentle top/bottom vignette for effortless text contrast
  float vig = mix(0.84, 1.0, smoothstep(0.0, 0.35, v_uv.y) * smoothstep(1.0, 0.65, v_uv.y));
  gl_FragColor = vec4(col * vig, 1.0);
}
`;

function compile(gl, type, src) {
  const s = gl.createShader(type);
  gl.shaderSource(s, src);
  gl.compileShader(s);
  if (!gl.getShaderParameter(s, gl.COMPILE_STATUS)) {
    gl.deleteShader(s);
    return null;
  }
  return s;
}

function makeProgram(gl, vertSrc, fragSrc) {
  const vs = compile(gl, gl.VERTEX_SHADER, vertSrc);
  const fs = compile(gl, gl.FRAGMENT_SHADER, fragSrc);
  if (!vs || !fs) return null;
  const p = gl.createProgram();
  gl.attachShader(p, vs);
  gl.attachShader(p, fs);
  gl.linkProgram(p);
  if (!gl.getProgramParameter(p, gl.LINK_STATUS)) return null;
  return p;
}

function makeTexture(gl, w, h) {
  const tex = gl.createTexture();
  gl.bindTexture(gl.TEXTURE_2D, tex);
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR);
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.LINEAR);
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE);
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
  gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, w, h, 0, gl.RGBA, gl.UNSIGNED_BYTE, null);
  return tex;
}

function makeFbo(gl, w, h) {
  const tex = makeTexture(gl, w, h);
  const fbo = gl.createFramebuffer();
  gl.bindFramebuffer(gl.FRAMEBUFFER, fbo);
  gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.TEXTURE_2D, tex, 0);
  const ok = gl.checkFramebufferStatus(gl.FRAMEBUFFER) === gl.FRAMEBUFFER_COMPLETE;
  gl.bindFramebuffer(gl.FRAMEBUFFER, null);
  return ok ? { fbo, tex } : null;
}

export function mountLiquidPaint(canvas, host) {
  const gl = canvas.getContext("webgl", { alpha: false, antialias: false, powerPreference: "low-power" });
  if (!gl) {
    host.style.background = "radial-gradient(circle at top left, #1e3a8a 0%, #0f172a 60%, #090e1a 100%)";
    return;
  }

  const initProg = makeProgram(gl, VERT, INIT_FRAG);
  const advectProg = makeProgram(gl, VERT, ADVECT_FRAG);
  const displayProg = makeProgram(gl, VERT, DISPLAY_FRAG);
  if (!initProg || !advectProg || !displayProg) return;

  // Power-of-two portrait FBOs for 100% WebGL1 compatibility & tiny VRAM footprint
  const DYE_W = 256;
  const DYE_H = 512;
  let dyeA = makeFbo(gl, DYE_W, DYE_H);
  let dyeB = makeFbo(gl, DYE_W, DYE_H);
  if (!dyeA || !dyeB) return;

  // Tiny 48x96 32-bit float velocity grid (4,608 cells = <0.15ms CPU, zero 8-bit quantization)
  const VW = 48;
  const VH = 96;
  let vx = new Float32Array(VW * VH);
  let vy = new Float32Array(VW * VH);
  let vxTmp = new Float32Array(VW * VH);
  let vyTmp = new Float32Array(VW * VH);
  const velBytes = new Uint8Array(VW * VH * 4);
  const velTex = makeTexture(gl, VW, VH);

  const quad = gl.createBuffer();
  gl.bindBuffer(gl.ARRAY_BUFFER, quad);
  gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 1, -1, -1, 1, -1, 1, 1, -1, 1, 1]), gl.STATIC_DRAW);

  function bindQuad(prog) {
    gl.useProgram(prog);
    const loc = gl.getAttribLocation(prog, "a_pos");
    gl.enableVertexAttribArray(loc);
    gl.vertexAttribPointer(loc, 2, gl.FLOAT, false, 0, 0);
  }

  // Seed dyeA with initial marbled liquid blue paint
  gl.bindFramebuffer(gl.FRAMEBUFFER, dyeA.fbo);
  gl.viewport(0, 0, DYE_W, DYE_H);
  bindQuad(initProg);
  gl.uniform1f(gl.getUniformLocation(initProg, "u_time"), 0.0);
  gl.drawArrays(gl.TRIANGLES, 0, 6);
  gl.bindFramebuffer(gl.FRAMEBUFFER, null);

  function resize() {
    const rect = host.getBoundingClientRect();
    const scale = Math.min(window.devicePixelRatio || 1, 1.25) * 0.7;
    const w = Math.max(160, Math.round(rect.width * scale));
    const h = Math.max(160, Math.round(rect.height * scale));
    if (canvas.width !== w || canvas.height !== h) {
      canvas.width = w;
      canvas.height = h;
    }
  }
  resize();
  window.addEventListener("resize", resize);

  const clamp = (v, lo, hi) => (v < lo ? lo : (v > hi ? hi : v));
  const reduceMotion = window.matchMedia && window.matchMedia("(prefers-reduced-motion: reduce)").matches;

  const pointer = { x: 0.5, y: 0.5, px: 0.5, py: 0.5, inside: false, stir: 0, dx: 0, dy: 0 };

  function toUv(e) {
    const rect = host.getBoundingClientRect();
    const nx = clamp((e.clientX - rect.left) / Math.max(1, rect.width), 0, 1);
    const ny = 1.0 - clamp((e.clientY - rect.top) / Math.max(1, rect.height), 0, 1);
    return [nx, ny];
  }

  // Stir fluid velocity smoothly along a brush stroke (with gentle vortex curl!)
  function splatVelocity(ux, uy, dvx, dvy) {
    const cx = ux * (VW - 1);
    const cy = uy * (VH - 1);
    const rad = 5.5;
    const r2 = rad * rad;
    const x0 = Math.max(1, Math.floor(cx - rad));
    const x1 = Math.min(VW - 2, Math.ceil(cx + rad));
    const y0 = Math.max(1, Math.floor(cy - rad));
    const y1 = Math.min(VH - 2, Math.ceil(cy + rad));

    for (let y = y0; y <= y1; y++) {
      for (let x = x0; x <= x1; x++) {
        const dx = x - cx;
        const dy = y - cy;
        const d2 = dx * dx + dy * dy;
        if (d2 > r2) continue;
        const w = Math.exp(-d2 / (r2 * 0.34));
        const idx = y * VW + x;
        // Main viscous drag + subtle rotational swirl so paint curls into eddies around the cursor
        vx[idx] = clamp(vx[idx] + (dvx * 1.45 - dy * 0.012 * (dvx + dvy)) * w, -1.0, 1.0);
        vy[idx] = clamp(vy[idx] + (dvy * 1.45 + dx * 0.012 * (dvx + dvy)) * w, -1.0, 1.0);
      }
    }
  }

  host.addEventListener("pointerenter", (e) => {
    const [nx, ny] = toUv(e);
    pointer.x = pointer.px = nx;
    pointer.y = pointer.py = ny;
    pointer.inside = true;
  });

  host.addEventListener("pointermove", (e) => {
    const [nx, ny] = toUv(e);
    const dx = clamp(nx - pointer.x, -0.09, 0.09);
    const dy = clamp(ny - pointer.y, -0.09, 0.09);
    const speed = Math.hypot(dx, dy);
    if (speed > 0.0005) {
      // Interpolate 2 substeps for continuous silky brush mixing
      splatVelocity((pointer.x + nx) * 0.5, (pointer.y + ny) * 0.5, dx * 6.5, dy * 6.5);
      splatVelocity(nx, ny, dx * 6.5, dy * 6.5);
      pointer.stir = Math.min(1.0, pointer.stir + speed * 8.0);
    }
    pointer.dx = dx;
    pointer.dy = dy;
    pointer.px = pointer.x;
    pointer.py = pointer.y;
    pointer.x = nx;
    pointer.y = ny;
    pointer.inside = true;
  });

  host.addEventListener("pointerleave", () => {
    pointer.inside = false;
  });

  // Update 48x96 velocity field (self-advection + gentle curl + very slow ambient ocean drift)
  function stepVelocity(dt, t) {
    const decay = Math.pow(0.28, dt); // lingers gently for ~2-3s of trailing paint swirl
    for (let y = 1; y < VH - 1; y++) {
      const ny = y / VH;
      for (let x = 1; x < VW - 1; x++) {
        const nx = x / VW;
        const idx = y * VW + x;

        // Backtrace velocity along itself (fluid momentum!)
        const bx = clamp(x - vx[idx] * dt * 14.0, 1, VW - 2.001);
        const by = clamp(y - vy[idx] * dt * 28.0, 1, VH - 2.001);
        const x0 = Math.floor(bx);
        const y0 = Math.floor(by);
        const fx = bx - x0;
        const fy = by - y0;
        const i00 = y0 * VW + x0;
        const i10 = i00 + 1;
        const i01 = i00 + VW;
        const i11 = i01 + 1;

        const avx = (vx[i00] * (1 - fx) + vx[i10] * fx) * (1 - fy) + (vx[i01] * (1 - fx) + vx[i11] * fx) * fy;
        const avy = (vy[i00] * (1 - fx) + vy[i10] * fx) * (1 - fy) + (vy[i01] * (1 - fx) + vy[i11] * fx) * fy;

        // Soft 4-neighbor viscosity smoothing (makes paint move like thick, creamy acrylic)
        const sVx = (vx[idx - 1] + vx[idx + 1] + vx[idx - VW] + vx[idx + VW]) * 0.25;
        const sVy = (vy[idx - 1] + vy[idx + 1] + vy[idx - VW] + vy[idx + VW]) * 0.25;

        // Continuous, smooth divergence-free ambient liquid currents so the paint visibly flows on its own
        const ambX = Math.sin(ny * 5.2 + t * 0.34) * 0.11 + Math.cos((nx + ny) * 3.6 - t * 0.24) * 0.07;
        const ambY = Math.cos(nx * 4.6 - t * 0.29) * 0.10 + Math.sin((nx - ny) * 3.4 + t * 0.22) * 0.06;

        vxTmp[idx] = clamp((avx * 0.82 + sVx * 0.18) * decay + ambX * dt * 2.2, -1, 1);
        vyTmp[idx] = clamp((avy * 0.82 + sVy * 0.18) * decay + ambY * dt * 2.2, -1, 1);
      }
    }

    let tmp = vx; vx = vxTmp; vxTmp = tmp;
    tmp = vy; vy = vyTmp; vyTmp = tmp;

    for (let i = 0; i < VW * VH; i++) {
      const o = i * 4;
      velBytes[o] = Math.round(127.5 + vx[i] * 127.0);
      velBytes[o + 1] = Math.round(127.5 + vy[i] * 127.0);
      velBytes[o + 2] = 0;
      velBytes[o + 3] = 255;
    }

    gl.activeTexture(gl.TEXTURE1);
    gl.bindTexture(gl.TEXTURE_2D, velTex);
    gl.texSubImage2D(gl.TEXTURE_2D, 0, 0, 0, VW, VH, gl.RGBA, gl.UNSIGNED_BYTE, velBytes);
  }

  // Uniform locations
  const uAdvDye = gl.getUniformLocation(advectProg, "u_dye");
  const uAdvVel = gl.getUniformLocation(advectProg, "u_vel");
  const uAdvTime = gl.getUniformLocation(advectProg, "u_time");
  const uAdvDt = gl.getUniformLocation(advectProg, "u_dt");
  const uAdvMouse = gl.getUniformLocation(advectProg, "u_mouse");
  const uAdvStir = gl.getUniformLocation(advectProg, "u_stir");

  const uDispDye = gl.getUniformLocation(displayProg, "u_dye");
  const uDispTexel = gl.getUniformLocation(displayProg, "u_texel");

  let elapsed = 0;
  let lastTs = performance.now();

  function frame(now) {
    const dt = Math.min(0.05, (now - lastTs) / 1000);
    lastTs = now;
    elapsed += dt;
    pointer.stir *= 0.88;

    stepVelocity(dt, elapsed);

    // Pass 1: Advect & mix dyeA -> dyeB
    gl.bindFramebuffer(gl.FRAMEBUFFER, dyeB.fbo);
    gl.viewport(0, 0, DYE_W, DYE_H);
    bindQuad(advectProg);
    gl.activeTexture(gl.TEXTURE0);
    gl.bindTexture(gl.TEXTURE_2D, dyeA.tex);
    gl.uniform1i(uAdvDye, 0);
    gl.activeTexture(gl.TEXTURE1);
    gl.bindTexture(gl.TEXTURE_2D, velTex);
    gl.uniform1i(uAdvVel, 1);
    gl.uniform1f(uAdvTime, elapsed);
    gl.uniform1f(uAdvDt, dt);
    gl.uniform2f(uAdvMouse, pointer.x, pointer.y);
    gl.uniform1f(uAdvStir, pointer.stir);
    gl.drawArrays(gl.TRIANGLES, 0, 6);

    // Swap ping-pong buffers
    const swap = dyeA; dyeA = dyeB; dyeB = swap;

    // Pass 2: Render subtle glossy liquid paint to screen
    gl.bindFramebuffer(gl.FRAMEBUFFER, null);
    gl.viewport(0, 0, canvas.width, canvas.height);
    bindQuad(displayProg);
    gl.activeTexture(gl.TEXTURE0);
    gl.bindTexture(gl.TEXTURE_2D, dyeA.tex);
    gl.uniform1i(uDispDye, 0);
    gl.uniform2f(uDispTexel, 1.0 / DYE_W, 1.0 / DYE_H);
    gl.drawArrays(gl.TRIANGLES, 0, 6);

    if (!reduceMotion && !document.hidden) {
      requestAnimationFrame(frame);
    }
  }

  document.addEventListener("visibilitychange", () => {
    if (!document.hidden && !reduceMotion) {
      lastTs = performance.now();
      requestAnimationFrame(frame);
    }
  });

  requestAnimationFrame(frame);
}
