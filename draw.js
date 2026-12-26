// The drawings -- the circuit, the waves, the legend, the minimap -- as triangles and letters the view hands over, drawn
// with WebGL. Light is added up linearly, as the Unity version did it, so a glow or a soft edge weighs what it did there.
const STRIDE = 15, LETTER = 6, SHELL = 50;

const VERTEX = `#version 300 es
layout(location=0) in vec3 at; layout(location=1) in vec4 ink; layout(location=2) in vec2 corner;
uniform vec4 turn; uniform vec4 put; uniform float alpha;
out vec4 colour; out vec2 uv; out float marks;
vec3 light(vec3 c){ return mix(c/12.92, pow((c+0.055)/1.055, vec3(2.4)), step(0.04045, c)); }
void main(){
  vec2 p = vec2(turn.x*at.x+turn.z*at.y+put.x, turn.y*at.x+turn.w*at.y+put.y);
  gl_Position = vec4(p*put.zw-1.0, 0.0, 1.0);
  colour = vec4(light(ink.rgb), ink.a*alpha); uv = corner; marks = at.z;
}`;
const FLAT = `#version 300 es
precision highp float; in vec4 colour; in vec2 uv; in float marks; out vec4 to; uniform sampler2D sheet; uniform int kind;
// A wire's dashes and bars, counted along it in uv.x. How much of this pixel, "wide" across, a mark of length "on" in every 1 covers.
float upTo(float x, float on){ return floor(x)*on + min(fract(x), on); }
float cover(float x, float on, float wide){ return (upTo(x+wide*0.5, on) - upTo(x-wide*0.5, on))/wide; }
void main(){ to = colour;
  float wide = max(length(vec2(dFdx(uv.x), dFdy(uv.x))), 1e-6);
  if(marks<0.0) to.a *= cover(uv.x, -marks, wide);
  else if(marks>0.0){   // bars at 45 degrees, 0.3 thick, "marks" to either side
    const float R = 1.41421356; float lean = uv.x-uv.y, thick = 0.3*R;
    float on = fract(lean+0.5)-0.5;
    to.a *= cover(lean+thick*0.5, thick, wide*R) * clamp((marks*R-abs(on+2.0*uv.y)/R)/wide+0.5, 0.0, 1.0);
  }
  if(kind==1) to.a *= texture(sheet, uv).r; else if(kind==2) to *= texture(sheet, uv); }`;
const WHOLE = `#version 300 es
void main(){ gl_Position = vec4(vec2((gl_VertexID<<1)&2, gl_VertexID&2)*2.0-1.0, 0.0, 1.0); }`;
const SHOW = `#version 300 es
precision highp float; out vec4 to; uniform sampler2D sheet;
void main(){ vec3 c = texelFetch(sheet, ivec2(gl_FragCoord.xy), 0).rgb;
  to = vec4(mix(c*12.92, 1.055*pow(max(c,vec3(0.0)), vec3(1.0/2.4))-0.055, step(0.0031308, c)), 1.0); }`;

const ATLAS = 2048;

export class Drawings {
  constructor(canvas, over, heap) {
    this.canvas = canvas;
    this.over = over;
    this.heap = heap;
    const gl = this.gl = canvas.getContext('webgl2', { alpha: false, antialias: false, depth: false, powerPreference: 'high-performance' });
    if (!gl) throw new Error('This browser has no WebGL 2, which BitSorter draws with.');
    this.meshes = new Map();
    this.texts = new Map();
    this.textures = new Map();
    this.flat = this.program(VERTEX, FLAT, ['turn', 'put', 'alpha', 'kind', 'sheet']);
    this.show = this.program(WHOLE, SHOW, ['sheet']);
    this.empty = gl.createVertexArray();
    this.letters = this.vertices(true);
    this.quads = new Float32Array(5 * 4 * 1024);
    this.inks = new Uint32Array(this.quads.buffer);
    this.target = null;
    this.glyphs = new Map();
    this.atlas = gl.createTexture();
    gl.bindTexture(gl.TEXTURE_2D, this.atlas);
    gl.texStorage2D(gl.TEXTURE_2D, 1, gl.R8, ATLAS, ATLAS);
    this.sampling(gl.LINEAR);
    this.shelf = { x: 1, y: 1, tall: 0 };
    this.pen = document.createElement('canvas').getContext('2d', { willReadFrequently: true });
    this.last = null;
  }

  sampling(way) {
    const gl = this.gl;
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, way);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, way);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
  }

  program(vertex, fragment, names) {
    const gl = this.gl, p = gl.createProgram();
    for (const [kind, text] of [[gl.VERTEX_SHADER, vertex], [gl.FRAGMENT_SHADER, fragment]]) {
      const s = gl.createShader(kind);
      gl.shaderSource(s, text);
      gl.compileShader(s);
      if (!gl.getShaderParameter(s, gl.COMPILE_STATUS) && !gl.isContextLost()) throw new Error(gl.getShaderInfoLog(s));
      gl.attachShader(p, s);
    }
    gl.linkProgram(p);
    const at = { p };
    for (const n of names) at[n] = gl.getUniformLocation(p, n);
    return at;
  }

  // Points, colours and corners in buffers of their own, or for letters one buffer of all three.
  vertices(letters) {
    const gl = this.gl, m = { array: gl.createVertexArray(), points: gl.createBuffer(), sizes: {} };
    gl.bindVertexArray(m.array);
    gl.enableVertexAttribArray(0);
    gl.enableVertexAttribArray(1);
    gl.bindBuffer(gl.ARRAY_BUFFER, m.points);
    if (letters) {
      gl.enableVertexAttribArray(2);
      gl.vertexAttribPointer(0, 2, gl.FLOAT, false, 20, 0);
      gl.vertexAttribPointer(2, 2, gl.FLOAT, false, 20, 8);
      gl.vertexAttribPointer(1, 4, gl.UNSIGNED_BYTE, true, 20, 16);
      return m;
    }
    gl.vertexAttribPointer(0, 3, gl.FLOAT, false, 12, 0);
    m.colours = gl.createBuffer();
    gl.bindBuffer(gl.ARRAY_BUFFER, m.colours);
    gl.vertexAttribPointer(1, 4, gl.UNSIGNED_BYTE, true, 0, 0);
    m.triangles = gl.createBuffer();
    gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, m.triangles);
    return m;
  }

  fill(m, name, kind, bytes) {
    const gl = this.gl;
    gl.bindBuffer(kind, m[name]);
    if ((m.sizes[name] || 0) < bytes.length) {
      m.sizes[name] = Math.ceil(bytes.length * 1.5);
      gl.bufferData(kind, m.sizes[name], gl.DYNAMIC_DRAW);
    }
    gl.bufferSubData(kind, 0, bytes);
  }

  mesh(id, points, colours, corners, count, triangles, triangleCount) {
    const gl = this.gl, heap = this.heap();
    let m = this.meshes.get(id);
    if (!m) this.meshes.set(id, m = this.vertices(false));
    gl.bindVertexArray(m.array);
    this.fill(m, 'points', gl.ARRAY_BUFFER, heap.subarray(points, points + count * 12));
    this.fill(m, 'colours', gl.ARRAY_BUFFER, heap.subarray(colours, colours + count * 4));
    if (corners) {
      if (!m.corners) {
        m.corners = gl.createBuffer();
        gl.bindBuffer(gl.ARRAY_BUFFER, m.corners);
        gl.vertexAttribPointer(2, 2, gl.FLOAT, false, 0, 0);
      }
      this.fill(m, 'corners', gl.ARRAY_BUFFER, heap.subarray(corners, corners + count * 8));
      gl.enableVertexAttribArray(2);
    } else if (m.corners) gl.disableVertexAttribArray(2);
    this.fill(m, 'triangles', gl.ELEMENT_ARRAY_BUFFER, heap.subarray(triangles, triangles + triangleCount * 4));
    m.count = triangleCount;
    // What goes over the shell is drawn by the sheet over it, from a copy of its own.
    if (m.over) this.keep(m, points, colours, count, triangles);
    else m.kept = null;
  }

  keep(m, points, colours, count, triangles) {
    const heap = this.heap();
    m.kept = {
      points: new Float32Array(heap.slice(points, points + count * 12).buffer), colours: heap.slice(colours, colours + count * 4),
      triangles: new Int32Array(heap.slice(triangles, triangles + m.count * 4).buffer),
    };
  }

  text(id, letters, count) {
    this.texts.set(id, new Int32Array(this.heap().slice(letters, letters + count * 4).buffer));
  }

  texture(id, width, height, pixels) {
    const gl = this.gl, t = this.textures.get(id) || gl.createTexture();
    this.textures.set(id, t);
    gl.bindTexture(gl.TEXTURE_2D, t);
    gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, width, height, 0, gl.RGBA, gl.UNSIGNED_BYTE, this.heap().subarray(pixels, pixels + width * height * 4));
    this.sampling(gl.LINEAR);
  }

  drop(id) {
    const gl = this.gl, m = this.meshes.get(id);
    this.texts.delete(id);
    if (!m) return;
    this.meshes.delete(id);
    gl.deleteVertexArray(m.array);
    for (const b of ['points', 'colours', 'corners', 'triangles']) if (m[b]) gl.deleteBuffer(m[b]);
  }

  // ---- letters ----

  // A letter at a size of whole eighths of a pixel, standing on one of four places across a pixel.
  glyph(font, code, size, across) {
    const key = ((font * 65536 + code) * 8192 + size) * 4 + across;
    let g = this.glyphs.get(key);
    if (g !== undefined) return g;
    const pen = this.pen, px = size / 8, face = `${px}px bs${font}`, letter = String.fromCharCode(code);
    pen.font = face;
    const box = pen.measureText(letter);
    const left = Math.ceil(box.actualBoundingBoxLeft) + 2, up = Math.ceil(box.actualBoundingBoxAscent) + 2;
    const w = left + Math.ceil(box.actualBoundingBoxRight) + 3, h = up + Math.ceil(box.actualBoundingBoxDescent) + 2;
    if (!(w > 0 && h > 0) || w > ATLAS / 2 || h > ATLAS / 2) { this.glyphs.set(key, null); return null; }
    if (pen.canvas.width < w || pen.canvas.height < h) {
      pen.canvas.width = Math.max(pen.canvas.width, w, 64);
      pen.canvas.height = Math.max(pen.canvas.height, h, 64);
    }
    pen.clearRect(0, 0, w, h);
    pen.font = face;
    pen.fontKerning = 'none';
    pen.textRendering = 'geometricPrecision';
    pen.fillStyle = '#fff';
    pen.fillText(letter, left + across / 4, up);
    const s = this.shelf;
    if (s.x + w + 1 > ATLAS) { s.x = 1; s.y += s.tall + 1; s.tall = 0; }
    if (s.y + h + 1 > ATLAS) {
      // Full: every letter is made again as it is next asked for, those of the frame being drawn after it is drawn so far.
      this.flush();
      this.glyphs.clear();
      s.x = s.y = 1;
      s.tall = 0;
    }
    const from = pen.getImageData(0, 0, w, h).data, to = new Uint8Array(w * h);
    for (let i = 0; i < to.length; i++) to[i] = from[i * 4 + 3];
    const gl = this.gl;
    gl.activeTexture(gl.TEXTURE0);
    gl.bindTexture(gl.TEXTURE_2D, this.atlas);
    gl.pixelStorei(gl.UNPACK_ALIGNMENT, 1);
    gl.texSubImage2D(gl.TEXTURE_2D, 0, s.x, s.y, w, h, gl.RED, gl.UNSIGNED_BYTE, to);
    gl.pixelStorei(gl.UNPACK_ALIGNMENT, 4);
    g = { x: s.x, y: s.y, w, h, left, up };
    s.x += w + 1;
    s.tall = Math.max(s.tall, h);
    this.glyphs.set(key, g);
    return g;
  }

  // One text's letters added to those waiting, already where they go in pixels.
  spell(letters, items, at) {
    const A = items[at + 2], B = items[at + 3], C = items[at + 4], D = items[at + 5], E = items[at + 6], F = items[at + 7], alpha = items[at + 8];
    const floats = new Float32Array(letters.buffer), scale = Math.hypot(A, B), level = Math.abs(B) < 1e-4 && Math.abs(C) < 1e-4 && A > 0 && D > 0;
    for (let i = 0; i < letters.length; i += LETTER) {
      const x = floats[i + 1], y = floats[i + 2], size = Math.round(floats[i + 3] * scale * 8);
      if (size < 8) continue;
      const px = A * x + C * y + E, py = B * x + D * y + F;
      if (this.quadCount * 20 + 20 > this.quads.length) this.grow();
      const ink = letters[i + 4] >>> 0, shade = alpha === 1 ? ink : ((ink & 0xffffff) | (Math.round((ink >>> 24) * alpha) << 24)) >>> 0;
      if (level) {
        if (px < this.clipLeft - size || px > this.clipRight + size || py < this.clipFoot - size || py > this.clipTop + size) continue;
        const place = Math.floor(px * 4 + 0.5), whole = Math.floor(place / 4), base = Math.round(py);
        const g = this.glyph(letters[i + 5], letters[i], size, place - whole * 4);
        if (!g) continue;
        const l = whole - g.left, t = base + g.up;
        this.quad(l, t, l + g.w, t, l, t - g.h, l + g.w, t - g.h, g, shade);
      } else {
        const g = this.glyph(letters[i + 5], letters[i], size, 0);
        if (!g) continue;
        const ax = A / scale, ay = B / scale, ux = C / scale, uy = D / scale, l = -g.left, r = g.w - g.left, t = g.up, f = g.up - g.h;
        this.quad(px + ax * l + ux * t, py + ay * l + uy * t, px + ax * r + ux * t, py + ay * r + uy * t,
          px + ax * l + ux * f, py + ay * l + uy * f, px + ax * r + ux * f, py + ay * r + uy * f, g, shade);
      }
    }
  }

  grow() {
    const more = new Float32Array(this.quads.length * 2);
    more.set(this.quads);
    this.quads = more;
    this.inks = new Uint32Array(more.buffer);
  }

  quad(ax, ay, bx, by, cx, cy, dx, dy, g, ink) {
    const q = this.quads, inks = this.inks;
    let i = this.quadCount++ * 20;
    const l = g.x / ATLAS, r = (g.x + g.w) / ATLAS, t = g.y / ATLAS, f = (g.y + g.h) / ATLAS;
    q[i++] = ax; q[i++] = ay; q[i++] = l; q[i++] = t; inks[i++] = ink;
    q[i++] = bx; q[i++] = by; q[i++] = r; q[i++] = t; inks[i++] = ink;
    q[i++] = cx; q[i++] = cy; q[i++] = l; q[i++] = f; inks[i++] = ink;
    q[i++] = dx; q[i++] = dy; q[i++] = r; q[i++] = f; inks[i++] = ink;
  }

  flush() {
    const n = this.quadCount, gl = this.gl;
    if (!n) return;
    this.quadCount = 0;
    if (!this.six || this.six < n) {
      this.six = Math.max(1024, n * 2);
      const t = new Uint32Array(this.six * 6);
      for (let i = 0; i < this.six; i++) t.set([i * 4, i * 4 + 1, i * 4 + 2, i * 4 + 2, i * 4 + 1, i * 4 + 3], i * 6);
      this.sixes ||= gl.createBuffer();
      gl.bindVertexArray(this.letters.array);
      gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, this.sixes);
      gl.bufferData(gl.ELEMENT_ARRAY_BUFFER, t, gl.STATIC_DRAW);
    }
    gl.bindVertexArray(this.letters.array);
    gl.bindBuffer(gl.ARRAY_BUFFER, this.letters.points);
    gl.bufferData(gl.ARRAY_BUFFER, this.quads.subarray(0, n * 20), gl.STREAM_DRAW);
    gl.uniform4f(this.flat.turn, 1, 0, 0, 1);
    gl.uniform4f(this.flat.put, 0, 0, 2 / this.w, 2 / this.h);
    gl.uniform1f(this.flat.alpha, 1);
    gl.uniform1i(this.flat.kind, 1);
    gl.bindTexture(gl.TEXTURE_2D, this.atlas);
    gl.drawElements(gl.TRIANGLES, n * 6, gl.UNSIGNED_INT, 0);
  }

  // ---- a frame ----

  sheet(w, h) {
    const gl = this.gl;
    if (this.target && this.target.w === w && this.target.h === h) return this.target;
    if (this.target) { gl.deleteFramebuffer(this.target.frame); gl.deleteTexture(this.target.texture); }
    const t = this.target = { w, h, frame: gl.createFramebuffer(), texture: gl.createTexture() };
    gl.bindTexture(gl.TEXTURE_2D, t.texture);
    gl.texStorage2D(gl.TEXTURE_2D, 1, gl.SRGB8_ALPHA8, w, h);
    this.sampling(gl.NEAREST);
    gl.bindFramebuffer(gl.FRAMEBUFFER, t.frame);
    gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.TEXTURE_2D, t.texture, 0);
    return t;
  }

  paint(items, count, w, h, ground) {
    const gl = this.gl, t = this.sheet(w, h);
    this.w = w;
    this.h = h;
    this.quadCount = 0;
    gl.activeTexture(gl.TEXTURE0);
    gl.bindFramebuffer(gl.FRAMEBUFFER, t.frame);
    gl.viewport(0, 0, w, h);
    gl.disable(gl.SCISSOR_TEST);
    gl.clearColor(ground[0], ground[1], ground[2], 1);
    gl.clear(gl.COLOR_BUFFER_BIT);
    gl.enable(gl.SCISSOR_TEST);
    gl.enable(gl.BLEND);
    gl.blendFuncSeparate(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA, gl.ZERO, gl.ONE);
    gl.useProgram(this.flat.p);
    gl.bindTexture(gl.TEXTURE_2D, this.atlas);   // never the sheet being drawn on, even for a drawing that reads none
    let clip = '';
    const above = [];
    for (let i = 0; i < count; i++) {
      const at = i * STRIDE;
      if (items[at + 14] > SHELL) { above.push(at); continue; }
      const l = Math.round(items[at + 9]), f = Math.round(items[at + 10]), r = Math.round(items[at + 11]), top = Math.round(items[at + 12]);
      const now = l + ',' + f + ',' + r + ',' + top;
      if (now !== clip) {
        this.flush();
        clip = now;
        gl.scissor(l, f, Math.max(0, r - l), Math.max(0, top - f));
        this.clipLeft = l; this.clipFoot = f; this.clipRight = r; this.clipTop = top;
      }
      if (items[at] === 1) {
        const letters = this.texts.get(items[at + 1]);
        if (letters) this.spell(letters, items, at);
        continue;
      }
      const m = this.meshes.get(items[at + 1]);
      if (!m) continue;
      this.flush();
      gl.bindVertexArray(m.array);
      gl.uniform4f(this.flat.turn, items[at + 2], items[at + 3], items[at + 4], items[at + 5]);
      gl.uniform4f(this.flat.put, items[at + 6], items[at + 7], 2 / w, 2 / h);
      gl.uniform1f(this.flat.alpha, items[at + 8]);
      const sheet = this.textures.get(items[at + 13]);
      gl.uniform1i(this.flat.kind, sheet ? 2 : 0);
      if (sheet) gl.bindTexture(gl.TEXTURE_2D, sheet);
      gl.drawElements(gl.TRIANGLES, m.count, gl.UNSIGNED_INT, 0);
    }
    this.flush();
    gl.disable(gl.SCISSOR_TEST);
    gl.disable(gl.BLEND);
    return above;
  }

  draw(pointer, count) {
    const heap = this.heap(), items = new Float32Array(heap.slice(pointer, pointer + count * STRIDE * 4).buffer);
    const gl = this.gl, w = this.canvas.width, h = this.canvas.height;
    const above = this.paint(items, count, w, h, [0.0075, 0.0075, 0.0075]);
    gl.bindFramebuffer(gl.FRAMEBUFFER, null);
    gl.useProgram(this.show.p);
    gl.bindVertexArray(this.empty);
    gl.bindTexture(gl.TEXTURE_2D, this.target.texture);
    gl.drawArrays(gl.TRIANGLES, 0, 3);
    this.top(items, above);
  }

  picture(pointer, count, w, h, r, g, b, into) {
    const heap = this.heap(), items = new Float32Array(heap.slice(pointer, pointer + count * STRIDE * 4).buffer), gl = this.gl;
    const light = (c) => (c <= 0.04045 ? c / 12.92 : Math.pow((c + 0.055) / 1.055, 2.4));
    this.paint(items, count, w, h, [light(r), light(g), light(b)]);
    gl.readPixels(0, 0, w, h, gl.RGBA, gl.UNSIGNED_BYTE, this.heap().subarray(into, into + w * h * 4));
    gl.bindFramebuffer(gl.FRAMEBUFFER, null);
  }

  // What goes over the shell: the frame-rate counter, and the plain cover a change of style is made under.
  top(items, above) {
    const c = this.over;
    if (!above.length && !this.topped) return;
    this.topped = above.length > 0;
    if (c.width !== this.canvas.width || c.height !== this.canvas.height) { c.width = this.canvas.width; c.height = this.canvas.height; }
    const pen = c.getContext('2d'), h = c.height;
    pen.setTransform(1, 0, 0, 1, 0, 0);
    pen.clearRect(0, 0, c.width, h);
    for (const at of above) {
      const A = items[at + 2], B = items[at + 3], C = items[at + 4], D = items[at + 5], E = items[at + 6], F = items[at + 7];
      pen.globalAlpha = items[at + 8];
      if (items[at] === 1) {
        const letters = this.texts.get(items[at + 1]);
        if (!letters) continue;
        const floats = new Float32Array(letters.buffer);
        pen.fontKerning = 'none';
        for (let i = 0; i < letters.length; i += LETTER) {
          const x = floats[i + 1], y = floats[i + 2], ink = letters[i + 4];
          pen.font = `${floats[i + 3] * Math.hypot(A, B)}px bs${letters[i + 5]}`;
          pen.fillStyle = `rgba(${ink & 255},${(ink >> 8) & 255},${(ink >> 16) & 255},${(ink >>> 24) / 255})`;
          pen.fillText(String.fromCharCode(letters[i]), A * x + C * y + E, Math.round(h - (B * x + D * y + F)));
        }
        continue;
      }
      const m = this.meshes.get(items[at + 1]);
      if (!m) continue;
      const k = m.kept || this.readBack(m);
      m.over = true;
      for (let i = 0; i < k.triangles.length; i += 3) {
        const v = k.triangles[i] * 4;
        pen.fillStyle = `rgba(${k.colours[v]},${k.colours[v + 1]},${k.colours[v + 2]},${k.colours[v + 3] / 255})`;
        pen.beginPath();
        for (let j = 0; j < 3; j++) {
          const p = k.triangles[i + j] * 3, x = k.points[p], y = k.points[p + 1];
          pen[j ? 'lineTo' : 'moveTo'](A * x + C * y + E, h - (B * x + D * y + F));
        }
        pen.fill();
      }
    }
    pen.globalAlpha = 1;
  }

  readBack(m) {
    const gl = this.gl, triangles = new Int32Array(m.count);
    gl.bindVertexArray(m.array);
    gl.getBufferSubData(gl.ELEMENT_ARRAY_BUFFER, 0, triangles);
    const n = triangles.reduce((a, b) => Math.max(a, b), 0) + 1, points = new Float32Array(n * 3), colours = new Uint8Array(n * 4);
    gl.bindBuffer(gl.ARRAY_BUFFER, m.points);
    gl.getBufferSubData(gl.ARRAY_BUFFER, 0, points);
    gl.bindBuffer(gl.ARRAY_BUFFER, m.colours);
    gl.getBufferSubData(gl.ARRAY_BUFFER, 0, colours);
    return (m.kept = { triangles, points, colours });
  }
}
