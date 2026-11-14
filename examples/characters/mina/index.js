// Mina: a character as a package. She is a person from shapes, with long hair, arms with elbows and legs with knees.
// A script imports her and uses her with the verbs of each character:
//   import { mina } from "./characters/mina/index.js";
//   const guide = mina(s, { x: 400, y: 620, height: 640 });
//   s.play(guide.pointAt(chart), guide.costume("red"), guide.emote("happy"));
// Her tick gives her the behavior that no line of a script asks for: her hair swings after a move, her legs walk
// when her group moves, her head nods at the start of a sentence, and she looks around in a silence.
import { character } from "limelight/parts";

const skin = "#f2c9a0", dark = "#2a1b12", hair = "#5b3420", pants = "#27314f", shoe = "#151a2b";
const shirts = { blue: "#3fa7d6", red: "#e5484d", green: "#46a758", night: "#3b3f7a" };
const upper = 104, fore = 98, thigh = 112, shin = 108;
const degrees = radians => radians * 180 / Math.PI;
const clamp = (value, low, high) => Math.min(high, Math.max(low, value));
// Moves a value to a target by a part of the distance in each step.
const toward = (value, target, rate, step) => value + (target - value) * Math.min(1, rate * step);

// A limb of two parts: a group at the first joint with a line, and in it a group at the second joint with a line.
const limb = (parent, x, y, first, second, thickness, firstFill, secondFill, end) => {
  const top = parent.group({ x, y });
  const cover = top.line({ x1: 0, y1: 0, x2: 0, y2: first, thickness, fill: firstFill });
  const joint = top.group({ y: first });
  joint.line({ x1: 0, y1: 0, x2: 0, y2: second, thickness: thickness - 4, fill: secondFill });
  end(joint);
  return { top, joint, cover };
};

// A spring: a value that follows a target with a speed of its own, thus it goes past the target and comes back.
const spring = () => ({ value: 0, speed: 0 });
const swing = (part, target, stiff, damp, step) => {
  part.speed += (-stiff * (part.value - target) - damp * part.speed) * step;
  part.value += part.speed * step;
  return part.value;
};

export const mina = character({
  name: "Mina",
  height: 640,

  build(c, options) {
    const g = c.group, shirt = shirts[options.costume] ?? shirts.blue;
    g.ellipse({ y: 318, width: 260, height: 30, fill: "#000000", opacity: 0.3 });

    // The long hair at the back: two chains of three parts. Each part is a group in the part above it.
    const chain = x => {
      const parts = [];
      let parent = g, y = -250;
      for (let i = 0; i < 3; i++) {
        const part = parent.group({ x: i === 0 ? x : 0, y });
        part.rect({ y: 46, width: 72 - i * 8, height: 104, radius: 30, fill: hair });
        parts.push(part);
        parent = part;
        y = 88;
      }
      return parts;
    };
    const strands = [chain(-82), chain(82)];

    const legs = [-1, 1].map(side => limb(g, side * 44, 96, thigh, shin, 44, pants, pants,
      joint => joint.ellipse({ x: side * 10, y: shin + 4, width: 86, height: 38, fill: shoe })));
    const body = g.rect({ y: -18, width: 178, height: 250, radius: 44, fill: shirt });
    // A scarf, which shows only with the winter costume.
    const scarf = g.group({ y: -128, opacity: 0 });
    scarf.rect({ width: 150, height: 40, radius: 20, fill: "#ffb454" });
    scarf.rect({ x: 44, y: 46, width: 38, height: 90, radius: 14, fill: "#ffb454" });
    g.rect({ y: -146, width: 44, height: 50, fill: skin });
    const arms = [1, -1].map(side => limb(g, side * 92, -118, upper, fore, 38, shirt, skin,
      joint => joint.ellipse({ y: fore + 8, width: 40, height: 44, fill: skin })));

    // The head is a group, thus the face and the top of the hair nod together.
    const head = g.group({ y: -232 });
    head.ellipse({ width: 176, height: 196, fill: skin });
    head.rect({ y: -70, width: 190, height: 76, radius: 38, fill: hair });
    head.ellipse({ x: -76, y: -8, width: 46, height: 120, fill: hair });
    head.ellipse({ x: 76, y: -8, width: 46, height: 120, fill: hair });
    const cheeks = [-52, 52].map(x => head.ellipse({ x, y: 40, width: 40, height: 22, fill: "#ff7a90", opacity: 0.25 }));
    const whites = [-38, 38].map(x => head.ellipse({ x, y: 12, width: 40, height: 44, fill: "#ffffff" }));
    const pupils = [-38, 38].map(x => head.ellipse({ x, y: 14, width: 18, height: 22, fill: dark }));
    const brows = [-38, 38].map(x => head.line({ x1: x - 18, y1: -22, x2: x + 18, y2: -22, thickness: 6, fill: hair }));
    const mouth = head.ellipse({ y: 64, width: 46, height: 8, fill: "#7a2b2b" });

    Object.assign(c.state, {
      costume: shirt, look: { x: 0, y: 0 }, eyes: { x: 0, y: 0 }, mouth: 0, blink: 1.5 + c.random() * 3, idle: 0,
      mood: "neutral", face: { width: 46, brow: 0, cheek: 0.25 }, nod: -10, wave: -10, walk: 0, stride: 0,
      hair: [spring(), spring(), spring()], lean: spring(), last: null,
      // The angles of each arm: the shoulder and the elbow. An arm at rest hangs down, a little away from the body.
      arms: [[-7, -6], [7, 6]],
    });
    return { body, scarf, head, strands, legs, arms, whites, pupils, brows, mouth, cheeks };
  },

  on: {
    look: (c, data) => Object.assign(c.state, { target: null, look: { x: data.x ?? 0, y: data.y ?? 0 } }),
    lookAt: (c, target) => { c.state.target = target ?? null; },
    pointAt: (c, target) => { c.state.pointTarget = target ?? null; c.state.pointSide = null; },
    point: (c, side) => { c.state.pointSide = side; c.state.pointTarget = null; },
    rest: c => { c.state.pointSide = null; c.state.pointTarget = null; },
    // A timer uses the clock of the character, which goes on through a wait of the live presentation.
    wave: { seconds: 1.5, run: c => { c.state.wave = c.clock; } },
    hop: {
      seconds: 0.64,
      run: (c, pixels) => c.s.play(c.s.sequence(c.group.to({ y: c.home.y - (pixels ?? 80) }, 0.22, "easeOutCubic"), c.group.to({ y: c.home.y }, 0.42, "easeOutBounce"))),
    },
    // The costume is a color of the shirt, by its name or as a hex color. The winter costume also has a scarf.
    costume: (c, name) => {
      const fill = shirts[name] ?? (name === "winter" ? shirts.night : String(name).startsWith("#") ? name : shirts.blue);
      const parts = [c.parts.body, ...c.parts.arms.map(arm => arm.cover)];
      c.s.play(...parts.map(part => part.to({ fill }, 0.35)), c.parts.scarf.to({ opacity: name === "winter" ? 1 : 0 }, 0.35));
    },
    emote: (c, name) => { c.state.mood = name ?? "neutral"; },
    // She nods a little when she starts a sentence.
    sentenceStart: c => { c.state.nod = c.clock; },
  },

  tick(c, time, step) {
    const p = c.parts, st = c.state;

    // The speed of her group in the frame, in the pixels of her own space. Her legs and her hair follow it.
    const now = c.group.at(time);
    const speed = st.last ? (now.x - st.last.x) / step / now.scale : 0;
    const rise = st.last ? (now.y - st.last.y) / step / now.scale : 0;
    st.last = now;

    // The legs: a step for each stride of the move. With no move, the legs go back to a stand.
    st.walk = toward(st.walk, Math.min(1, Math.abs(speed) / 140), 8, step);
    st.stride += Math.abs(speed) * step / 46;
    p.legs.forEach((leg, i) => {
      const phase = st.stride + i * Math.PI, direction = Math.sign(speed) || 1;
      leg.top.set({ rotation: -direction * Math.sin(phase) * 30 * st.walk }, time);
      leg.joint.set({ rotation: direction * Math.max(0, Math.sin(phase + 1.2)) * 46 * st.walk }, time);
    });

    // The hair: each part of a chain swings against the move, and each lower part swings later and more.
    const push = clamp(-speed * 0.07 + rise * 0.02, -32, 32);
    st.hair.forEach((part, i) => swing(part, i === 0 ? push : st.hair[i - 1].value * 0.9, 90 - i * 22, 9 - i * 2, step));
    p.strands.forEach(chain => chain.forEach((part, i) => part.set({ rotation: st.hair[i].value * (i === 0 ? 1 : 0.7) }, time)));

    // The body leans into a move, breathes, and goes up and down with each step.
    const lean = swing(st.lean, clamp(speed * 0.012, -5, 5), 60, 12, step);
    p.body.set({ rotation: lean, height: 250 + 6 * (0.5 - 0.5 * Math.cos(c.clock * 1.9)) }, time);

    // The head: a nod at the start of a sentence, and a small move with the voice.
    const nodded = c.clock - st.nod, loud = c.loudness(time);
    const nod = nodded >= 0 && nodded < 0.45 ? Math.sin(nodded / 0.45 * Math.PI) * 7 : 0;
    p.head.set({ rotation: lean * 1.4 + nod * 0.6, y: -232 + nod - loud * 3 + Math.abs(Math.sin(st.stride)) * 6 * st.walk }, time);

    // The mouth follows the voice, and the mood changes its width, the brows and the cheeks.
    const moods = { happy: { width: 66, brow: -7, cheek: 0.6 }, surprised: { width: 34, brow: -14, cheek: 0.25 }, sad: { width: 36, brow: 6, cheek: 0.1 } };
    const mood = moods[st.mood] ?? { width: 46, brow: 0, cheek: 0.25 };
    for (const key of ["width", "brow", "cheek"]) st.face[key] = toward(st.face[key], mood[key], 8, step);
    // The mouth has the shape of the sound: open for an a, round for an o, and closed for an m.
    const shape = c.mouth(time), open = st.mood === "surprised" ? Math.max(shape.open, 0.5) : shape.open;
    p.mouth.set({ width: st.face.width - (6 + 22 * shape.round) * Math.min(1, open * 3), height: 8 + 36 * open }, time);
    p.brows.forEach(brow => brow.set({ y: st.face.brow }, time));
    p.cheeks.forEach(cheek => cheek.set({ opacity: st.face.cheek }, time));

    // The eyes: a blink at times that look random, and the pupils go to the thing that she looks at.
    if (c.clock >= st.blink + 0.16) st.blink = c.clock + 2 + c.random() * 3.5;
    const part = (c.clock - st.blink) / 0.16, lids = part < 0 || part > 1 ? 1 : Math.abs(part * 2 - 1);
    p.whites.forEach(eye => eye.set({ height: 4 + 40 * lids }, time));
    p.pupils.forEach(eye => eye.set({ height: 4 + 18 * lids }, time));
    let want = st.look;
    if (st.target) {
      const at = c.place(st.target, time), distance = Math.hypot(at.x, at.y + 218) || 1;
      want = { x: at.x / distance, y: (at.y + 218) / distance };
    } else if (!c.speaking(time) && st.look.x === 0 && st.look.y === 0) {
      // In a silence she looks around: a new direction after some seconds.
      if (c.clock > st.idle) {
        st.idle = c.clock + 1.2 + c.random() * 2.6;
        st.glance = c.random() < 0.4 ? { x: 0, y: 0 } : { x: c.random() * 2 - 1, y: c.random() * 0.5 - 0.2 };
      }
      want = st.glance ?? want;
    }
    st.eyes.x = toward(st.eyes.x, want.x, 10, step);
    st.eyes.y = toward(st.eyes.y, want.y, 10, step);
    p.pupils.forEach((pupil, i) => pupil.set({ x: (i ? 38 : -38) + st.eyes.x * 9, y: 14 + st.eyes.y * 8 }, time));

    // The arms. An arm that points reaches for its target: the shoulder and the elbow get the angles of a
    // triangle with the two parts of the arm and the line to the target as its sides.
    const wanted = [[-7 + lean, -6], [7 + lean, 6]];
    const waved = c.clock - st.wave;
    if (waved >= 0 && waved < 1.5) {
      wanted[0] = [-150, -40 + Math.sin(waved * 13) * 28];
    } else if (st.pointTarget || st.pointSide) {
      const at = st.pointTarget ? c.place(st.pointTarget, time) : { x: st.pointSide === "left" ? -400 : 400, y: -150 };
      const i = at.x >= 0 ? 0 : 1, side = i === 0 ? 1 : -1;
      const dx = at.x - side * 92, dy = at.y + 118;
      const reach = clamp(Math.hypot(dx, dy), Math.abs(upper - fore) + 1, (upper + fore) * 0.985);
      const base = Math.atan2(dy, dx);
      const first = Math.acos(clamp((upper * upper + reach * reach - fore * fore) / (2 * upper * reach), -1, 1));
      const bend = Math.PI - Math.acos(clamp((upper * upper + fore * fore - reach * reach) / (2 * upper * fore), -1, 1));
      // The elbow bends to the outside of the body. A part with a rotation of zero points down.
      wanted[i] = [degrees(base + side * first) - 90, -side * degrees(bend)];
    }
    st.arms = st.arms.map((angles, i) => angles.map((angle, k) => toward(angle, wanted[i][k], 11, step)));
    p.arms.forEach((arm, i) => {
      arm.top.set({ rotation: st.arms[i][0] }, time);
      arm.joint.set({ rotation: st.arms[i][1] }, time);
    });
  },
});
