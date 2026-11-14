// The video about Limelight. A voice explains what Limelight does, and each scene shows it.
// The voice is the Kokoro engine, thus the first run downloads the speech program and the speech model.
//
// The files in assets/promo:
//   music.m4a                    "Digital Lemonade" by Kevin MacLeod (incompetech.com), license CC BY 4.0
//   *.svg                        icons from Lucide (lucide.dev), license ISC, with a white stroke
//   whoosh.m4a, pop.m4a          sounds from the lavfi sources of ffmpeg
//   earth-wide.mp4, earth.mp4    "Spinning Earth with clouds, atmosphere, and night lights", NASA's Scientific
//                                Visualization Studio, svs.gsfc.nasa.gov/5570, as parts with a smaller size
//   launch-wide.mp4, launch.mp4, "Artemis I Isolated Launch Views", NASA, images.nasa.gov, the video
//   flame.mp4                    KSC-20221116-MH-AJN01-0001-Artemis_I_Isolated_Launch_Views-3314595, as parts
//   business-chart.json          "Business chart" by nanoagency, a Lottie animation. A video that uses it must give this credit.
//   presenter.png, overview.png  limelight frame examples/hello.js --at 2 --presenter
//                                limelight frame examples/parts.js --overview  (each scaled to a width of 1120)
import { barChart } from "limelight/parts";

presentation({
  width: 1920, height: 1080, fps: 30, background: "#080c18", perspective: 1400,
  speech: "kokoro", voice: "bm_fable", motionBlur: true, transition: "dissolve", duck: 0.3, loudness: -16,
});

const C = {
  text: "#ffffff", dim: "#9fb3c8", lime: "#b7f04a", blue: "#3fa7d6", warm: "#ffb454",
  panel: ["#22304f", "#131b30"], dark: "#0a0f1c", code: "#d6deeb",
};
const assets = "assets/promo/";

// Slow waves in dark colors. The shader is the background of each scene.
const waves = `
uniform float2 iResolution;
uniform float iTime;

half4 main(float2 position) {
  float2 uv = position / iResolution;
  float t = iTime * 0.25;
  float wave = sin(uv.x * 5.0 + t) + sin(uv.y * 3.5 - t * 1.3) + sin((uv.x + uv.y) * 4.0 + t * 0.7);
  float level = 0.5 + 0.5 * sin(wave);
  float3 dark = float3(0.03, 0.05, 0.10);
  float3 bright = mix(float3(0.10, 0.22, 0.42), float3(0.20, 0.36, 0.16), uv.x);
  return half4(half3(mix(dark, bright, level * 0.6)), 1.0);
}`;

const show = (node, seconds = 0.4) => node.to({ opacity: 1 }, seconds);
const hide = (node, seconds = 0.4) => node.to({ opacity: 0 }, seconds);
const sound = (s, name, volume = 0.5) => s.audio(assets + name + ".m4a", { volume, duck: 1 });

// Brings in a node that the script made with an opacity of 0 and a small scale.
const pop = (s, node) => {
  sound(s, "pop", 0.35);
  return node.to({ opacity: 1, scale: 1 }, 0.5, "spring");
};

// The background, the name of the tool at the top right, and a heading with a small line above it. These nodes
// keep their place while the camera of a scene moves.
const page = (s, number, title) => {
  s.shader(waves, { fixed: true });
  s.text("Limelight", { id: "logo", x: 1740, y: 96, size: 44, bold: true, fill: C.lime, fixed: true });
  if (!title) return;
  s.text(number, { x: 120, y: 84, size: 30, bold: true, align: "left", fill: C.lime, fixed: true });
  // The words of the heading come in one after the other, while the scene continues.
  const heading = s.split(title, { x: 120, y: 150, size: 72, bold: true, align: "left", fill: C.text, fixed: true, by: "word" });
  s.background(() => s.play(heading.in({ y: 36, opacity: 0 }, { each: 0.08, seconds: 0.45 })));
};

const panel = (parent, width, height, options = {}) =>
  parent.rect({ width, height, radius: 24, gradient: C.panel, shadow: { y: 18, blur: 44 }, ...options });

// A card with an icon, a title and a line of detail.
const iconCard = (s, x, y, icon, title, detail, color) => {
  const card = s.group({ x, y, opacity: 0, scale: 0.7 });
  panel(card, 380, 250, { stroke: color, strokeWidth: 3 });
  card.image(assets + icon + ".svg", { y: -58, width: 84 });
  card.text(title, { y: 28, size: 44, bold: true, fill: color });
  card.text(detail, { y: 84, size: 28, fill: C.dim });
  return card;
};

// A small label with an outline.
const chip = (parent, text, color, options = {}) => parent.row(
  { padding: 16, opacity: 0, background: { fill: C.dark, radius: 14, stroke: color, strokeWidth: 3 }, ...options },
  row => row.text(text, { size: 30, mono: options.mono ?? false, bold: !(options.mono ?? false), fill: color }));

// ---------------------------------------------------------------------------------------------------------------
// The thumbnail. The render command puts it into the MP4 as its cover and writes it as promo.png. The live
// presentation shows it until the presenter presses Space.
const glow = `
uniform float2 iResolution;

half4 main(float2 position) {
  float2 uv = position / iResolution;
  float lightRight = smoothstep(0.75, 0.0, distance(uv, float2(0.78, 0.45)));
  float lightLeft = smoothstep(0.6, 0.0, distance(uv, float2(0.05, 1.0)));
  float3 color = float3(0.02, 0.04, 0.09) + float3(0.10, 0.36, 0.52) * lightRight + float3(0.30, 0.42, 0.08) * lightLeft;
  return half4(half3(color), 1.0);
}`;

thumbnail(s => {
  s.shader(glow);

  // The code, on a panel that is not level.
  const code = s.group({ x: 1478, y: 518, rotation: -5 });
  code.rect({ width: 795, height: 600, radius: 42, gradient: ["#1c2a48", "#0d1424"], stroke: C.lime, strokeWidth: 8, shadow: { y: 39, blur: 105, opacity: 0.7 } });
  ["#ff5f57", "#febc2e", "#28c840"].forEach((fill, i) => code.ellipse({ x: -342 + i * 45, y: -248, width: 27, height: 27, fill }));
  code.code('scene("hook", s => {\n  s.say("This video\n    is a script.");\n  s.play(title.to(\n    { scale: 1 }, 0.7));\n});', { x: -348, y: 38, size: 50, lineHeight: 1.5, fill: C.code });

  // The words, with a dark shadow that keeps them clear on the bright area.
  const shadow = { y: 9, blur: 36, opacity: 0.8 };
  s.text("THIS VIDEO", { x: 84, y: 255, size: 159, bold: true, align: "left", fill: C.text, shadow });
  s.text("IS A SCRIPT", { x: 84, y: 435, size: 159, bold: true, align: "left", gradient: [C.lime, "#e6ff8a"], gradientAngle: 0, shadow });
  s.row({ x: 84, y: 645, anchor: "left", padding: 30, background: { fill: C.lime, radius: 24 } },
    row => row.text("no editor. one file.", { size: 66, bold: true, fill: C.dark }));
  s.text("Limelight", { x: 84, y: 930, size: 144, bold: true, align: "left", fill: C.lime, shadow });
});

// ---------------------------------------------------------------------------------------------------------------
scene("hook", { title: "This video is a script" }, s => {
  // The Earth turns behind the scene. It continues to turn while the live presentation waits.
  const earth = s.video(assets + "earth-wide.mp4", { x: 960, y: 540, width: 1920, loop: true, ambient: true });
  s.audio(assets + "music.m4a", { loop: true, volume: 0.5, fadeIn: 1.5, fadeOut: 3 });

  const source = [
    'scene("hook", s => {',
    '  const title = s.text("Limelight", { size: 240, scale: 0 });',
    '  s.say("This video is a script.");',
    '  s.play(title.to({ scale: 1 }, 0.7, "spring"));',
    '});',
  ].join("\n");
  // A panel of glass: the rectangle makes the picture behind it not sharp.
  const back = s.rect({ x: 960, y: 520, width: 1500, height: 420, radius: 24, fill: "#0b1326", stroke: C.blue, strokeWidth: 2, backdropBlur: 26, shadow: { y: 18, blur: 44 }, opacity: 0 });
  const code = s.code(source, { x: 280, y: 520, size: 36, fill: C.code, reveal: 0 });
  const glow = { y: 8, blur: 40, opacity: 0.9 };
  const title = s.text("Limelight", { id: "logo", x: 960, y: 450, size: 240, bold: true, fill: C.lime, opacity: 0, scale: 0, shadow: glow });
  const line = s.split("Presentations and videos from a script.", { x: 960, y: 660, size: 60, bold: true, fill: C.text, shadow: glow, by: "word" });

  s.wait(0.8);
  s.play(back.to({ opacity: 0.72 }, 0.5));
  s.say("This video is a script.", () => s.play(code.to({ reveal: 1 }, 2.6, "linear")));
  s.say("No editor made it, and no slide program. One file of JavaScript made each frame that you see.");
  s.say("Its name is Limelight.", () => {
    sound(s, "whoosh");
    s.play(hide(back, 0.3), hide(code, 0.3), earth.to({ opacity: 0.55 }, 0.7), title.to({ opacity: 1, scale: 1 }, 0.7, "spring"));
    s.play(line.in({ y: 40, opacity: 0 }, { each: 0.07 }));
  });
  s.wait(1.2);
  s.waitForInput();
});

// ---------------------------------------------------------------------------------------------------------------
scene("outputs", { title: "One script, two outputs", transition: "slideUp" }, s => {
  page(s, "THE IDEA", "One script. Two outputs.");

  const script = iconCard(s, 330, 560, "file-code", "Script", "deck.js", C.lime);
  const timeline = iconCard(s, 900, 560, "layers", "Timeline", "scenes, nodes, marks", C.blue);
  const video = iconCard(s, 1530, 400, "film", "Video", "a linear MP4", C.warm);
  const live = iconCard(s, 1530, 720, "presentation", "Live player", "it waits for you", C.warm);
  const arrow = (points, color) => s.line({ points, thickness: 6, fill: color, arrow: true, progress: 0 });
  const first = arrow([[530, 560], [620, 560], [700, 560]], C.dim);
  const toVideo = arrow([[1100, 520], [1210, 520], [1210, 400], [1330, 400]], C.dim);
  const toLive = arrow([[1100, 600], [1210, 600], [1210, 720], [1330, 720]], C.dim);
  let systems;
  s.row({ x: 900, y: 850, gap: 24 }, row => {
    systems = ["macOS", "Linux", "Windows"].map(name => chip(row, name, C.blue));
  });

  s.wait(0.5);
  s.say("A script runs one time, and it records a {timeline}.", {
    timeline: () => { s.play(first.to({ progress: 1 }, 0.4)); s.play(pop(s, timeline)); },
  }, () => s.play(pop(s, script)));
  s.say("From that timeline, Limelight makes a {video}, and a {live} presentation that waits for you.", {
    video: () => { s.play(toVideo.to({ progress: 1 }, 0.4)); s.play(pop(s, video)); },
    live: () => { s.play(toLive.to({ progress: 1 }, 0.4)); s.play(pop(s, live)); },
  });
  s.say("The live player is one program for Mac, Linux and Windows. It needs no install.", () => {
    s.stagger(0.3, ...systems.map(system => show(system)));
  });
  s.wait(0.6);
  s.waitForInput();
});

// ---------------------------------------------------------------------------------------------------------------
scene("script", { title: "The script is the source", transition: "iris" }, s => {
  page(s, "THE SCRIPT", "A node is one line.");

  const source = [
    'const box = s.rect({ fill: lime, scale: 0 });',
    's.play(box.to({ scale: 1 }, 0.6, "spring"));',
    's.play(box.to({ x: 400, rotation: 180 }, 1));',
    's.play(box.along(curve, 1.4));',
    's.row({ gap: 40 }, row => cards(row));',
  ].join("\n");
  panel(s, 900, 470, { x: 540, y: 580 });
  const code = s.code(source, { x: 130, y: 580, size: 30, lineHeight: 2.2, fill: C.code, reveal: 0 });
  const mark = s.rect({ ...code.lineBox(0), x: 540, width: 860, height: 56, radius: 10, fill: "#2f4a2a", opacity: 0, layer: -1 });
  const lineY = i => code.lineBox(i).y;
  const step = lines => [code.to({ reveal: code.revealFor(lines) }, 0.7, "linear"), mark.to({ y: lineY(lines - 1), opacity: 1 }, 0.3)];

  // The stage: the picture that the lines make.
  const left = 1160, right = 1700, middle = 580;
  s.rect({ x: 1430, y: middle, width: 760, height: 470, radius: 24, fill: C.dark, stroke: C.blue, strokeWidth: 3 });
  const box = s.rect({ x: left, y: middle, width: 130, height: 130, radius: 28, gradient: [C.lime, "#5fb53a"], scale: 0 });
  let cards;
  s.row({ x: 1430, y: middle, gap: 40 }, row => {
    cards = [C.lime, C.blue, C.warm].map(color => row.rect({ width: 170, height: 220, radius: 22, fill: color, opacity: 0 }));
  });

  s.wait(0.5);
  s.say("A node is one line of code.", () => s.play(...step(1)));
  s.say("An animation is one more line, with a duration and an easing.", () => {
    s.play(...step(2));
    sound(s, "pop", 0.35);
    s.play(box.to({ scale: 1 }, 0.6, "spring"));
  });
  s.say("A node moves, it turns, and it follows a curve.", () => {
    s.play(...step(3));
    s.play(box.to({ x: right, rotation: 180 }, 1));
    s.play(...step(4));
    s.play(box.along([{ x: 1560, y: middle - 150 }, { x: 1430, y: middle + 110 }, { x: 1300, y: middle - 150 }, { x: left, y: middle }], 1.4));
  });
  s.say("Rows, columns and grids find each position, thus you write no pixel math.", () => {
    s.play(...step(5), box.to({ opacity: 0, scale: 0 }, 0.4));
    s.stagger(0.2, ...cards.map(card => show(card)));
  });
  s.wait(0.6);
  s.waitForInput();
});

// ---------------------------------------------------------------------------------------------------------------
scene("motion", { title: "Each property is a track" }, s => {
  page(s, "MOTION", "Each property is a track.");
  const top = 420;

  // Three cards. The card at the back comes to the front.
  const fills = ["#27496d", "#7b2d43", "#2d6a4f"];
  const stack = fills.map((fill, i) => s.rect({ x: 330 + i * 60, y: top - 50 + i * 50, width: 300, height: 200, radius: 22, fill, stroke: "#ffffff", strokeWidth: 3, shadow: { y: 10, blur: 30 } }));
  s.text("layer", { x: 390, y: 640, size: 34, mono: true, fill: C.dim });

  // A cube of six faces in a group. Each face plays a video in a loop.
  const size = 240, half = size / 2;
  const cube = s.group({ x: 960, y: top, rotationX: -24, rotationY: 30 });
  const faces = [
    { z: half }, { z: -half, rotationY: 180 }, { x: half, rotationY: 90 },
    { x: -half, rotationY: -90 }, { y: -half, rotationX: 90 }, { y: half, rotationX: -90 },
  ];
  faces.forEach((face, i) => cube.video(assets + ["earth", "launch", "flame"][i % 3] + ".mp4",
    { ...face, width: size, height: size, loop: true, ambient: true, stroke: C.lime, strokeWidth: 4 }));
  s.text("s.video(), z, rotationY", { x: 960, y: 640, size: 34, mono: true, fill: C.dim });

  // A word that comes into focus.
  const focus = s.text("Focus", { x: 1530, y: top, size: 130, bold: true, gradient: [C.lime, C.blue], gradientAngle: 0, blur: 24, opacity: 0.5 });
  s.text("blur, opacity, fill", { x: 1530, y: 640, size: 34, mono: true, fill: C.dim });

  // One ball for each of three easings.
  const names = ["easeOutCubic", "spring", "easeOutBounce"];
  const balls = names.map((name, i) => {
    const y = 716 + i * 50;
    s.text(name, { x: 330, y, size: 30, mono: true, align: "left", fill: C.dim });
    s.line({ x1: 640, y1: y, x2: 1600, y2: y, thickness: 2, fill: "#2a3a5c" });
    return s.ellipse({ x: 640, y, width: 36, height: 36, fill: [C.lime, C.blue, C.warm][i] });
  });

  s.wait(0.5);
  s.say("Each property of a node is a track, and an animation changes a track.", () => {
    s.play(focus.to({ blur: 0, opacity: 1 }, 1.4));
  });
  s.say("A layer puts a node in {front}. True perspective gives it {depth}.", {
    front: () => {
      s.play(stack[0].to({ x: 150, rotation: -8 }, 0.4));
      s.play(stack[0].to({ layer: 1 }, 0));
      s.play(stack[0].to({ x: 330, rotation: 0 }, 0.4));
    },
    depth: () => s.play(cube.to({ rotationY: 210 }, 1.6, "easeInOutCubic")),
  });
  s.say("A video is a node as each other node. Six videos play on the faces of this cube.", () => {
    s.play(cube.to({ rotationY: 570, rotationX: 24 }, 4, "easeInOutCubic"));
  });
  s.say("Twelve easings give the motion its character.", () => {
    s.play(...balls.map((ball, i) => ball.to({ x: 1600 }, 1.5, names[i])));
  });
  s.wait(0.6);
  s.waitForInput();
});

// ---------------------------------------------------------------------------------------------------------------
scene("camera", { title: "A camera", transition: "blur" }, s => {
  page(s, "CAMERA", "Each scene has a camera.");

  // Three large cards in a row that is more than two times as wide as the frame.
  const places = [
    ["file-code", "Write", "One file of JavaScript.", C.lime],
    ["sparkles", "Review", "Each fault, with its line.", C.blue],
    ["presentation", "Present", "A video, or a live talk.", C.warm],
  ];
  const middle = 600, step = 1500;
  places.forEach(([icon, title, detail, color], i) => {
    const card = s.group({ x: 400 + i * step, y: middle });
    panel(card, 1000, 600, { stroke: color, strokeWidth: 6 });
    card.image(assets + icon + ".svg", { y: -130, width: 200 });
    card.text(title, { y: 50, size: 110, bold: true, fill: color });
    card.text(detail, { y: 200, size: 60, fill: C.text });
    if (i > 0) s.line({ x1: 400 + (i - 1) * step + 540, y1: middle, x2: 400 + i * step - 540, y2: middle, thickness: 10, fill: C.dim, arrow: true });
  });
  const call = s.code("s.play(s.camera.to({ x: 3400, zoom: 1, rotation: -4 }, 1.2));", { x: 120, y: 226, size: 30, fill: C.code, fixed: true, opacity: 0 });

  // The camera starts far away, thus the frame shows the three cards.
  const look = (i, zoom, rotation = 0, seconds = 1.2) => s.camera.to({ x: 400 + i * step, y: 540, zoom, rotation }, seconds);
  s.play(look(1, 0.42, 0, 0));
  s.wait(0.5);
  s.say("Each scene has a camera, and this scene is much wider than the frame.");
  s.say("The camera {zooms} in on a detail, it {moves} across the picture, and it {turns}.", {
    zooms: () => s.play(look(0, 1.1), show(call)),
    moves: () => s.play(look(1, 1.1)),
    turns: () => s.play(look(2, 1, -4)),
  });
  s.say("The heading has a fixed place, thus it stays while the camera moves.", () => s.play(look(1, 0.42, 0, 1.6), hide(call)));
  s.wait(0.6);
  s.waitForInput();
});

// ---------------------------------------------------------------------------------------------------------------
scene("content", { title: "Code, formulas and charts" }, s => {
  page(s, "CONTENT", "Code, formulas and charts.");

  const before = `function frames(timeline) {
  const count = timeline.duration * timeline.fps;
  return Math.round(count);
}`;
  const after = `function frames(timeline) {
  if (timeline.scenes.length === 0) {
    return 0;
  }
  const count = timeline.duration * timeline.fps;
  return Math.ceil(count);
}`;
  panel(s, 980, 480, { x: 570, y: 570 });
  const code = s.codeChange([before, after], { x: 120, y: 520, size: 30, fill: C.code });

  const formula = s.formula(String.raw`x = \frac{-b \pm \sqrt{b^2 - 4ac}}{2a}`, { x: 1480, y: 370, size: 60, opacity: 0, scale: 0.7 });
  const chart = barChart(s, [
    { label: "draft", value: 3 }, { label: "review", value: 5 }, { label: "final", value: 9 },
  ], { x: 1480, y: 710, height: 190, barWidth: 110, gap: 60, opacity: 0 });

  s.wait(0.5);
  s.say("Code has syntax colors. A change moves the lines that stay, and it marks the lines that are new.", () => {
    s.wait(1.6);
    s.play(code.next(1));
  });
  s.say("A formula comes from LaTeX, with no picture file.", () => s.play(pop(s, formula)));
  s.say("Charts, tables and diagrams are parts that you import.", () => {
    s.play(show(chart.group, 0.3));
    s.stagger(0.3, ...chart.animations);
  });
  s.wait(0.6);
  s.waitForInput();
});

// ---------------------------------------------------------------------------------------------------------------
// A small scene that plays in a frame of the scene after it.
const mini = inner => {
  inner.text("A scene in a scene", { x: 960, y: 260, size: 170, bold: true, fill: C.text });
  const box = inner.rect({ x: 360, y: 680, width: 360, height: 360, radius: 70, gradient: [C.lime, C.blue] });
  inner.play(box.to({ x: 1560, rotation: 180 }, 1.6));
  inner.play(box.to({ x: 360, rotation: 0 }, 1.6));
};

scene("effects", { title: "A clip, effects and rich text", transition: "glitch" }, s => {
  page(s, "LOOK", "A clip, effects and rich text.");

  // The Earth, behind a shape that opens from its center.
  const view = s.group({ x: 430, y: 430, clip: { width: 0, height: 380, radius: 40 } });
  view.video(assets + "earth-wide.mp4", { width: 1100, loop: true, ambient: true });

  // Two circles of light that mix with the picture below them.
  const lights = [C.blue, C.warm].map((fill, i) => s.ellipse({ x: 1160 + i * 300, y: 360, width: 420, height: 420, fill, opacity: 0, blur: 60, blend: "add" }));
  // Three cards, each with one effect. The strength of each effect starts at zero.
  const cards = ["glow", "glitch", "grain"].map((name, i) => {
    const card = s.group({ x: 1010 + i * 300, y: 360, opacity: 0, effect: name, effectValue: 0 });
    card.rect({ width: 260, height: 170, radius: 26, gradient: [C.lime, C.blue], gradientAngle: 0 });
    card.text(name, { size: 48, bold: true, fill: C.dark });
    return card;
  });
  const rich = s.text("One text has **bold** words, `code`, and a [color](#b7f04a).", { x: 1310, y: 540, size: 44, width: 860, fill: C.text, opacity: 0 });

  const inside = s.embed(mini, { x: 1090, y: 760, width: 520, radius: 20, stroke: C.blue, strokeWidth: 3, background: C.dark, rotationY: -28, loop: true, opacity: 0 });
  const spin = s.lottie(assets + "business-chart.json", { x: 1590, y: 750, width: 460, loop: true, opacity: 0 });

  s.wait(0.5);
  s.say("A clip shows a picture from behind an edge.", () => s.play(view.to({ clipWidth: 700 }, 1.2)));
  s.say("An effect is a shader on a node: {glow}, {glitch} and {grain}. A blend mode adds light.", {
    glow: () => s.play(show(cards[0]), cards[0].to({ effect: 1 }, 0.5)),
    glitch: () => s.play(show(cards[1]), cards[1].to({ effect: 1 }, 0.5)),
    grain: () => s.play(show(cards[2]), cards[2].to({ effect: 1 }, 0.5)),
  }, () => {
    s.wait(3.6);
    s.play(...lights.map(light => light.to({ opacity: 0.55 }, 0.8)));
  });
  s.say("One text has bold words, code and color.", () => s.play(show(rich)));
  s.say("A scene plays in a scene, and a Lottie file from a design program plays as a node.", () => {
    s.play(show(inside));
    s.wait(2);
    s.play(show(spin));
  });
  s.say("A shader also draws the change to the next scene.");
  s.wait(0.4);
  s.waitForInput();
});

// ---------------------------------------------------------------------------------------------------------------
scene("voice", { title: "A voice from a local model" }, s => {
  page(s, "VOICE", "The words set the timing.");

  // Bars that move as a sound level does.
  const bars = Array.from({ length: 28 }, (_, i) =>
    s.rect({ x: 420 + i * 40, y: 440, width: 20, height: 24, radius: 10, fill: i % 2 ? C.blue : C.lime }));
  const speak = seconds => bars.map((bar, i) => {
    const steps = Math.max(2, Math.round(seconds / 0.3));
    return s.sequence(...Array.from({ length: steps }, (_, k) =>
      bar.to({ height: k === steps - 1 ? 24 : 40 + 170 * Math.abs(Math.sin(i * 1.7 + k * 2.3)) }, seconds / steps, "easeInOutQuad")));
  });
  s.image(assets + "mic.svg", { x: 240, y: 440, width: 120 });

  const call = s.code('s.say("An animation starts at the exact {word}.",\n  { word: () => s.play(pop(mark)) });', { x: 300, y: 660, size: 34, fill: C.code, opacity: 0 });
  const mark = s.row({ x: 1560, y: 660, padding: 22, opacity: 0, scale: 0.6, background: { fill: C.lime, radius: 16 } },
    row => row.text("{word}", { size: 44, mono: true, bold: true, fill: C.dark }));
  let chips;
  s.row({ x: 960, y: 830, gap: 30 }, row => {
    chips = [
      chip(row, "a voice from Kokoro", C.lime),
      chip(row, "the voice of the author", C.blue),
      chip(row, "captions and subtitles", C.warm),
      chip(row, "music under the voice", C.dim),
    ];
  });

  s.wait(0.5);
  s.say("This voice is a local model. It runs on your computer, and it is free.", () => {
    s.play(...speak(3.6), show(chips[0]));
  });
  s.say("A cue in a sentence starts an animation at the exact {word}.", { word: () => s.play(pop(s, mark)) }, () => {
    s.play(show(call), ...speak(2.4));
  });
  s.say("You can also record your own voice, one sentence at a time.", () => s.play(...speak(2.4), show(chips[1])));
  s.say("Each sentence is a caption and a subtitle, and the music goes down while the voice sounds.", () => {
    s.play(...speak(3.6), show(chips[2]), show(chips[3]).delay(2));
  });
  s.wait(0.6);
  s.waitForInput();
});

// ---------------------------------------------------------------------------------------------------------------
scene("languages", { title: "One video for each language", transition: "pixelate" }, s => {
  page(s, "LANGUAGES", "One script, each language.");

  const sentences = {
    en: "One script gives a video for each language.",
    es: "Un guion da un video para cada idioma.",
    fr: "Un script donne une vidéo pour chaque langue.",
  };
  const source = [
    'presentation({ languages: ["en", "es", "fr"] });',
    '',
    's.say(tr({',
    ...Object.entries(sentences).map(([code, text]) => `  ${code}: "${text}",`),
    '}));',
  ].join("\n");
  panel(s, 1060, 440, { x: 620, y: 540 });
  const code = s.code(source, { x: 130, y: 540, size: 30, lineHeight: 1.7, fill: C.code });
  const mark = s.rect({ ...code.lineBox(3), x: 620, width: 1020, height: 50, radius: 10, fill: "#2f4a2a", opacity: 0, layer: -1 });

  // One video for each language. The card of the language that sounds has a bright outline.
  const videos = Object.keys(sentences).map((name, i) => {
    const card = s.group({ x: 1500, y: 370 + i * 170, opacity: 0.35 });
    const edge = panel(card, 520, 140, { stroke: C.dim, strokeWidth: 3 });
    card.image(assets + "film.svg", { x: -190, width: 64 });
    card.text(`deck-${name}.mp4`, { x: 40, size: 40, mono: true, fill: C.text });
    return { card, edge };
  });
  const command = s.code("limelight render deck.js --language all", { x: 130, y: 812, size: 34, fill: C.code, opacity: 0 });
  const speak = i => s.play(mark.to({ y: code.lineBox(3 + i).y, opacity: 1 }, 0.3), videos[i].card.to({ opacity: 1 }, 0.3), videos[i].edge.to({ stroke: C.lime }, 0.3),
    ...videos.filter((_, other) => other !== i).map(video => video.edge.to({ stroke: C.dim }, 0.3)));

  s.wait(0.5);
  s.say(sentences.en, () => speak(0));
  s.say(sentences.es, { voice: "ef_dora" }, () => speak(1));
  s.say(sentences.fr, { voice: "ff_siwis" }, () => speak(2));
  s.say("Each language has its own voice and its own timing. One command makes all the videos.", () => {
    s.play(hide(mark, 0.3), ...videos.map(video => video.edge.to({ stroke: C.lime }, 0.3)));
    s.wait(2);
    s.play(show(command));
  });
  s.wait(0.6);
  s.waitForInput();
});

// ---------------------------------------------------------------------------------------------------------------
scene("live", { title: "A live presentation", transition: "slideRight" }, s => {
  page(s, "ON STAGE", "The same script, live.");

  const view = s.image(assets + "presenter.png", { x: 640, y: 540, width: 960, radius: 18, stroke: C.blue, strokeWidth: 3, shadow: { y: 18, blur: 44 }, opacity: 0, scale: 0.9 });
  const overview = s.image(assets + "overview.png", { x: 640, y: 540, width: 960, radius: 18, stroke: C.lime, strokeWidth: 3, opacity: 0 });

  // A phone with the buttons of the remote.
  const phone = s.group({ x: 1500, y: 520, opacity: 0, scale: 0.7 });
  phone.rect({ width: 300, height: 540, radius: 44, fill: C.dark, stroke: "#ffffff", strokeWidth: 5, shadow: { y: 18, blur: 44 } });
  phone.rect({ y: -150, width: 240, height: 135, radius: 10, gradient: C.panel });
  phone.text("Limelight", { y: -150, size: 30, bold: true, fill: C.lime });
  phone.rect({ x: -62, y: 30, width: 110, height: 110, radius: 22, fill: "#22304f" });
  phone.rect({ x: 62, y: 30, width: 110, height: 110, radius: 22, fill: C.lime });
  phone.text("Back", { x: -62, y: 30, size: 28, bold: true, fill: C.text });
  phone.text("Next", { x: 62, y: 30, size: 28, bold: true, fill: C.dark });
  phone.text("00:42", { y: 170, size: 56, bold: true, fill: C.text });

  let calls;
  s.row({ x: 960, y: 870, gap: 26 }, row => {
    calls = ["waitForInput()", "loopUntilInput()", "choice()", "goTo({ if })", "setState()"].map(text => chip(row, text, C.warm, { mono: true }));
  });

  s.wait(0.5);
  s.say("On stage, the same script is a live presentation.", () => s.play(view.to({ opacity: 1, scale: 1 }, 0.6, "easeOutCubic")));
  s.say("The presenter view has your notes, the next scene, and a clock.");
  s.say("One key shows each scene, and your phone is the {remote}.", { remote: () => s.play(pop(s, phone)) }, () => {
    s.play(show(overview, 0.5), hide(view, 0.5));
  });
  s.say("A scene can wait, loop, or branch on a key. A quiz keeps a score.", () => {
    s.stagger(0.35, ...calls.map(call => show(call)));
  });
  s.wait(0.6);
  s.waitForInput();
});

// ---------------------------------------------------------------------------------------------------------------
scene("shapes", { title: "One script, each shape" }, s => {
  page(s, "OUTPUTS", "One script, each shape.");

  // A frame that changes its shape, with a heading and two lines in it.
  const frame = s.group({ x: 520, y: 560 });
  const edge = frame.rect({ width: 640, height: 360, radius: 20, fill: C.dark, stroke: C.lime, strokeWidth: 4, shadow: { y: 18, blur: 44 } });
  const bar = frame.rect({ y: -90, width: 420, height: 34, radius: 17, fill: C.lime });
  const lines = [0, 70].map(y => frame.rect({ y, width: 520, height: 22, radius: 11, fill: "#3a4a6c" }));
  const shape = (width, height) => [
    edge.to({ width, height }, 0.7), bar.to({ y: -height / 4, width: width * 0.66 }, 0.7),
    ...lines.map((line, i) => line.to({ width: width * 0.8, y: i * 60 }, 0.7)),
  ];
  const command = s.code("limelight render deck.js --size tall", { x: 200, y: 845, size: 30, fill: C.code, opacity: 0 });

  const outputs = [
    ["film", "MP4", "with chapters and subtitles", C.warm],
    ["file-code", "Outline", "Markdown gives a first script", C.lime],
    ["package", "Package", "the player and the bundle", C.blue],
    ["clapperboard", "Talk", "a record of your live talk", C.warm],
  ];
  const cards = outputs.map(([icon, title, detail, color], i) => {
    const card = s.group({ x: 1180 + (i % 2) * 400, y: 430 + Math.floor(i / 2) * 290, opacity: 0, scale: 0.8 });
    panel(card, 360, 250, { stroke: color, strokeWidth: 3 });
    card.image(assets + icon + ".svg", { y: -78, width: 60 });
    card.text(title, { y: -14, size: 40, bold: true, fill: color });
    card.text(detail, { y: 60, size: 30, width: 320, fill: C.dim, lineHeight: 1.15 });
    return card;
  });

  s.wait(0.5);
  s.say("One script gives a wide video, a {square} video, and a {tall} video.", {
    square: () => s.play(...shape(420, 420)),
    tall: () => s.play(...shape(270, 480), show(command)),
  });
  s.say("An outline in Markdown gives the first script. A package holds the player and the presentation.", () => {
    s.play(pop(s, cards[1]));
    s.wait(2.2);
    s.play(pop(s, cards[2]));
  });
  s.say("The video has chapter marks and subtitles, and Limelight can record your live talk as a video.", () => {
    s.play(pop(s, cards[0]));
    s.wait(2.4);
    s.play(pop(s, cards[3]));
  });
  s.wait(0.6);
  s.waitForInput();
});

// ---------------------------------------------------------------------------------------------------------------
scene("model", { title: "A tool for a language model" }, s => {
  page(s, "FOR A MODEL", "A tool that a model can use.");
  const robot = s.image(assets + "bot.svg", { x: 1650, y: 480, width: 200, opacity: 0, scale: 0.6 });
  let tools;
  s.grid({ x: 1650, y: 780, columns: 2, gap: 16 }, grid => {
    tools = ["guide", "review", "diff", "check", "frame", "render"].map(name => chip(grid, name, C.lime, { mono: true }));
  });

  s.wait(0.4);
  s.say("Limelight is also a tool for a language model.", () => s.play(pop(s, robot)));
  // The terminal types in the background, thus the voice speaks while it types.
  s.background(() => {
    s.terminal([
      "$ limelight review deck.js",
      "3. \"pricing\" (line 42): 6.2 s, 58 words.",
      { print: "[overflow] line 47: The text \"Enterprise\" is wider than its box.", color: "#ff7b72" },
      { print: "[contrast] line 51: The text has a contrast of 2.1 to 1.", color: "#ff7b72" },
      { wait: 1.2 },
      "$ limelight diff deck.js -o diff.png",
      "1 scene changed: \"pricing\".",
      { print: "The check found no fault.", color: "#3fb950" },
    ], { x: 760, y: 560, title: "deck", rows: 9, columns: 66, size: 30, typeSpeed: 30 });
  });
  s.say("The review gives each scene, each fault, and the line that made it.");
  s.say("A model writes the script, reads the review, and corrects the line. An MCP server gives it each command as a {tool}.", {
    tool: () => s.stagger(0.15, ...tools.map(tool => show(tool, 0.3))),
  });
  s.wait(6);
  s.waitForInput();
});

// ---------------------------------------------------------------------------------------------------------------
scene("engine", { title: "Under the hood", transition: "fadeBlack" }, s => {
  page(s, "UNDER THE HOOD", "A frame is a pure function.");

  const stages = [
    ["Jint", "runs the script", C.lime],
    ["Timeline", "data, no code", C.blue],
    ["SkiaSharp", "draws a frame", C.warm],
    ["H.264", "ffmpeg, OpenH264", C.lime],
  ];
  const boxes = stages.map(([name, detail, color], i) => {
    const box = s.group({ x: 300 + i * 440, y: 420, opacity: 0 });
    panel(box, 340, 170, { stroke: color, strokeWidth: 3 });
    box.text(name, { y: -28, size: 46, bold: true, fill: color });
    box.text(detail, { y: 34, size: 28, fill: C.dim });
    return box;
  });
  const arrows = [0, 1, 2].map(i => s.line({ x1: 480 + i * 440, y1: 420, x2: 560 + i * 440, y2: 420, thickness: 6, fill: C.dim, arrow: true, progress: 0 }));
  const rule = s.code("frame = render(timeline, time)", { x: 640, y: 640, size: 44, fill: C.code, opacity: 0 });
  // The cores of a computer. Each one draws its own frames.
  const cores = Array.from({ length: 8 }, (_, i) => s.rect({ x: 590 + i * 106, y: 790, width: 86, height: 86, radius: 16, fill: "#22304f", stroke: C.blue, strokeWidth: 3, opacity: 0 }));
  let facts;
  s.row({ x: 960, y: 900, gap: 30 }, row => {
    facts = ["C# and .NET 10", "SDL3 player", "MIT license"].map(text => chip(row, text, C.dim));
  });

  s.wait(0.5);
  s.say("Under the hood, a JavaScript engine runs the script. Skia draws each frame, and a standard encoder writes the video.", () => {
    s.stagger(0.5, ...boxes.flatMap((box, i) => i === 0 ? [show(box)] : [arrows[i - 1].to({ progress: 1 }, 0.3), show(box)]));
  });
  s.say("A frame is a pure function of the timeline and a time. Thus the render uses each core of the computer, and the result is the same each time.", () => {
    s.play(show(rule, 0.5));
    s.wait(2.2);
    s.stagger(0.08, ...cores.map(core => show(core, 0.2)));
    s.stagger(0.08, ...cores.map(core => core.to({ fill: C.lime }, 0.3)));
  });
  s.say("It is open source, with the MIT license.", () => s.stagger(0.25, ...facts.map(fact => show(fact))));
  s.wait(0.6);
  s.waitForInput();
});

// ---------------------------------------------------------------------------------------------------------------
scene("end", { title: "Limelight", fadeOut: 1.5 }, s => {
  s.shader(waves);
  s.text("Limelight", { id: "logo", x: 960, y: 230, size: 220, bold: true, fill: C.lime });
  const line = s.split("Write the script. Get the show.", { x: 960, y: 400, size: 68, bold: true, fill: C.text, by: "word" });
  // A launch in a small frame. The engines start a moment after the scene does.
  const launch = s.video(assets + "launch-wide.mp4", { x: 960, y: 690, width: 640, height: 360, radius: 24, stroke: C.lime, strokeWidth: 4, shadow: { y: 18, blur: 44 }, opacity: 0, scale: 0.85 });
  const credit = s.text('Music: "Digital Lemonade" by Kevin MacLeod (incompetech.com), license CC BY 4.0.\nVideo of the Earth and of the launch: NASA. Animation: Business chart by nanoagency. Icons: Lucide. Voice: Kokoro.',
    { x: 960, y: 975, size: 26, lineHeight: 1.5, fill: C.dim, opacity: 0 });

  s.play(launch.to({ opacity: 1, scale: 1 }, 0.8, "easeOutCubic"));
  s.say("Limelight. Write the script. Get the show.", () => {
    s.wait(0.7);
    sound(s, "whoosh");
    // Confetti flies up from below the frame when the tag line comes in.
    s.particles({ x: 960, y: 1120, count: 220, speedMin: 700, speedMax: 1500, spread: 70, gravity: 900, life: 3.6, sizeMin: 14, sizeMax: 28 });
    s.play(line.in({ y: 40, opacity: 0, scale: 0.6 }, { each: 0.09, easing: "spring" }));
  });
  s.play(show(credit, 0.6));
  s.wait(7);
  s.waitForInput();
});
