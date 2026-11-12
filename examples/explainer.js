// An explainer: how Limelight works, in eight scenes.
// Each scene ends with a hold mark, thus the live player stops there until the presenter presses Space.
// The linear MP4 does not stop at a mark, thus each scene stays on the screen long enough to read it.
//
// The images assets/explainer-*.png are frames of this presentation. To make them again:
//   limelight frame examples/explainer.js --at 5.5,12.5,43 -o out/e.png  (then scale each PNG to 640 by 360)
//   limelight sheet examples/explainer.js --count 12 -o out/e.sheet.png (then keep the top part in the shape 16 to 9)
presentation({ width: 1920, height: 1080, fps: 30, background: "#0d1320" });

const C = {
  bg: "#0d1320", dark: "#080c15", panel: "#1a2436", line: "#3a4a66",
  text: "#eef2f7", muted: "#9aa9bd", lime: "#b7f04a", cyan: "#5cc8ff", warm: "#ffb454",
};

// The advance width of each character of Inter from the space to the tilde, in 1/1000 of the font size.
// A text node has its position at its center. The script uses these widths to put the left edge of a text at an x.
const REGULAR = [281, 288, 466, 633, 642, 982, 644, 300, 365, 365, 501, 662, 288, 460, 288, 360, 631, 407, 610, 618, 646, 593, 620, 566, 619, 620, 288, 302, 662, 662, 662, 511, 966, 690, 654, 730, 722, 601, 590, 746, 743, 269, 571, 672, 565, 903, 753, 765, 639, 765, 644, 642, 646, 744, 690, 985, 682, 679, 629, 365, 360, 365, 471, 456, 323, 562, 612, 571, 612, 583, 370, 613, 591, 242, 242, 549, 242, 876, 591, 600, 612, 612, 376, 528, 327, 591, 562, 818, 546, 562, 552, 426, 333, 426, 662];
const BOLD = [237, 338, 552, 649, 655, 1016, 672, 339, 377, 377, 559, 679, 334, 468, 334, 388, 674, 431, 630, 646, 676, 622, 649, 582, 651, 649, 334, 343, 679, 679, 679, 560, 1016, 747, 662, 740, 722, 607, 587, 750, 747, 281, 584, 719, 565, 932, 762, 771, 648, 777, 657, 655, 667, 732, 747, 1038, 738, 731, 664, 377, 388, 377, 487, 476, 365, 581, 630, 588, 630, 596, 398, 632, 623, 271, 271, 580, 271, 913, 623, 613, 630, 630, 407, 560, 366, 623, 600, 850, 580, 602, 573, 469, 372, 469, 679];

const widthOf = (text, size, bold) => {
  let units = 0;
  for (let i = 0; i < text.length; i++) units += (bold ? BOLD : REGULAR)[text.charCodeAt(i) - 32] || 600;
  return units * size / 1000;
};

// Adds a text node with its left edge at x. The parent is a scene or a group.
const left = (parent, text, x, y, options) =>
  parent.text(text, { ...options, x: x + widthOf(text, options.size || 48, options.bold) / 2, y });

// A group draws its nodes from the farthest to the nearest, and it measures the distance to the center of each node.
// A node in its own group at the center of the parent keeps the sequence of the calls.
const layer = group => group.group({});

const stars = (s, opacity) =>
  s.video("assets/space.mp4", { x: 960, y: 540, width: 1920, loop: true, ambient: true, opacity });

// The heading of a scene: a lime bar and a title at the top left.
const heading = (s, title) => {
  const bar = s.rect({ x: 105, y: 110, width: 10, height: 72, fill: C.lime, opacity: 0 });
  const text = left(s, title, 100, 110, { size: 68, bold: true, fill: C.text, opacity: 0 });
  const end = 140 + widthOf(title, 68, true) / 2;
  s.play(bar.to({ opacity: 1 }, 0.5, "easeOutCubic"), text.to({ opacity: 1, x: end }, 0.5, "easeOutCubic"));
};

// The end of a scene: a hold mark, then a rectangle in the background color hides the scene.
const close = s => {
  s.waitForInput();
  const cover = s.rect({ x: 960, y: 540, width: 1920, height: 1080, fill: C.bg, opacity: 0 });
  s.play(cover.to({ opacity: 1 }, 0.4));
};

// The head of an arrow that points to the right, with its tip at x.
const arrowHead = (s, x, y, fill) => [
  s.rect({ x: x - 10, y: y - 8, width: 28, height: 6, rotation: 40, fill, opacity: 0 }),
  s.rect({ x: x - 10, y: y + 8, width: 28, height: 6, rotation: -40, fill, opacity: 0 }),
];

// A horizontal line that grows from its left end.
const growLine = (s, from, to, y, fill) => {
  const node = s.rect({ x: from, y, width: to - from, height: 6, fill, scale: 0 });
  return { node, grow: () => node.to({ x: (from + to) / 2, scale: 1 }, 0.3, "easeOutCubic") };
};

// ---------------------------------------------------------------------------------------------------------------
scene("what", s => {
  const sky = stars(s, 0);
  s.audio("assets/tune.m4a", { loop: true, volume: 0.45, fadeIn: 1.5, fadeOut: 1.5 });

  const title = s.text("Limelight", { x: 960, y: 400, size: 220, bold: true, fill: C.lime, opacity: 0, scale: 0.85 });
  const line1 = s.text("A presentation from a script.", { x: 960, y: 620, size: 72, fill: C.text, opacity: 0 });
  const line2 = s.text("Not from a GUI.", { x: 960, y: 720, size: 72, fill: C.muted, opacity: 0 });

  s.play(sky.to({ opacity: 0.45 }, 0.6));
  s.caption("Limelight makes a presentation from a JavaScript script.");
  s.play(title.to({ opacity: 1, scale: 1 }, 0.8, "easeOutCubic"));
  s.wait(0.3);
  s.play(line1.to({ opacity: 1, y: 600 }, 0.6, "easeOutCubic"));
  s.wait(1.6);
  s.caption("There is no GUI. The script is the source.");
  s.play(line2.to({ opacity: 1, y: 700 }, 0.6, "easeOutCubic"));
  s.wait(2.4);
  close(s);
});

// ---------------------------------------------------------------------------------------------------------------
scene("script", s => {
  heading(s, "A script describes the presentation");

  // The left side: the script text.
  const panel = s.rect({ x: 600, y: 540, width: 1040, height: 560, fill: C.panel, opacity: 0 });
  const file = left(s, "deck.js", 120, 310, { size: 36, bold: true, fill: C.muted, opacity: 0 });
  const mark = s.rect({ x: 600, y: 390, width: 1000, height: 62, fill: C.lime, opacity: 0 });
  const code = [
    [0, 'presentation({ width: 1920, height: 1080 });'],
    [0, 'scene("intro", s => {'],
    [1, 'const t = s.text("Hello", { opacity: 0 });'],
    [1, 's.play(t.to({ opacity: 1, y: 340 }, 0.8));'],
    [1, 's.waitForInput();'],
    [0, '});'],
  ].map(([indent, text], i) =>
    left(s, text, 130 + indent * 44, 390 + i * 72, { size: 40, fill: C.text, opacity: 0 }));

  // The right side: the picture that the script makes.
  const cx = 1500, cy = 470;
  const border = s.rect({ x: cx, y: cy, width: 648, height: 368, fill: C.lime, scale: 0 });
  const frame = s.rect({ x: cx, y: cy, width: 640, height: 360, fill: C.dark, scale: 0 });
  const hello = s.text("Hello", { x: cx, y: cy + 50, size: 110, bold: true, fill: C.text, opacity: 0 });
  const pause = [-14, 14].map(dx => s.rect({ x: cx + 270 + dx, y: cy + 135, width: 14, height: 44, fill: C.warm, opacity: 0 }));
  const notes = ["A frame of 1920 by 1080", "A scene: intro", "A text node, not visible", "An animation of 0.8 s", "A hold mark"]
    .map(text => s.text(text, { x: cx, y: 720, size: 40, fill: C.cyan, opacity: 0 }));

  s.play(panel.to({ opacity: 1 }, 0.4), file.to({ opacity: 1 }, 0.4));
  s.caption("A script adds scenes, nodes and animations.");

  // Each line shows with the mark on it, and the right side shows the effect of the line.
  const step = (i, effects, seconds) => {
    s.play(mark.to({ y: 390 + i * 72, opacity: 0.16 }, 0.25), code[i].to({ opacity: 1 }, 0.25),
      ...notes.map((note, n) => note.to({ opacity: n === Math.min(i, 4) ? 1 : 0 }, 0.25)));
    if (effects.length > 0) s.play(...effects);
    s.wait(seconds);
  };
  step(0, [border.to({ scale: 1 }, 0.4, "easeOutCubic"), frame.to({ scale: 1 }, 0.4, "easeOutCubic")], 0.7);
  step(1, [], 1.0);
  step(2, [], 1.2);
  s.caption("An animation changes the properties of a node.");
  step(3, [hello.to({ opacity: 1, y: cy }, 0.8, "easeOutCubic")], 1.4);
  s.caption("A hold mark stops the playback until an input.");
  step(4, pause.map(bar => bar.to({ opacity: 1 }, 0.3)), 0.8);
  s.play(code[5].to({ opacity: 1 }, 0.25), mark.to({ opacity: 0 }, 0.25));
  s.wait(2.2);
  close(s);
});

// ---------------------------------------------------------------------------------------------------------------
scene("timeline", s => {
  heading(s, "The script runs one time");
  const sub = left(s, "It records a timeline: scenes, nodes, animations and marks.", 100, 205, { size: 44, fill: C.muted, opacity: 0 });

  // The rows of the timeline.
  const x0 = 380, rows = [];
  ["scenes", "animations", "marks"].forEach((name, i) =>
    rows.push(left(s, name, 100, [620, 705, 780][i], { size: 36, fill: C.muted, opacity: 0 })));
  const blocks = [["what", 380, 400], ["script", 780, 480], ["pipeline", 1260, 540]].map(([name, x, w]) => [
    s.rect({ x: x + w / 2, y: 620, width: w - 6, height: 64, fill: C.line, opacity: 0 }),
    left(s, name, x + 20, 620, { size: 36, fill: C.text, opacity: 0 }),
  ]).flat();
  const bars = [[400, 120], [560, 90], [800, 60], [880, 60], [960, 60], [1040, 130], [1280, 90], [1390, 90], [1500, 90], [1610, 160]]
    .map(([x, w]) => s.rect({ x: x + w / 2, y: 705, width: w, height: 22, fill: C.cyan, opacity: 0 }));
  const marks = [760, 1240, 1780].map(x => s.rect({ x, y: 780, width: 26, height: 26, rotation: 45, fill: C.warm, opacity: 0 }));

  // Three frames above the timeline, and the playhead.
  const times = [580, 1090, 1600];
  const shots = ["what", "script", "pipeline"].map((name, i) => ({
    rim: s.rect({ x: times[i], y: 410, width: 408, height: 233, fill: C.line, opacity: 0, scale: 0.8 }),
    edge: s.rect({ x: times[i], y: 410, width: 408, height: 233, fill: C.lime, opacity: 0, scale: 0.8 }),
    image: s.image("assets/explainer-" + name + ".png", { x: times[i], y: 410, width: 400, height: 225, opacity: 0, scale: 0.8 }),
  }));
  const head = s.rect({ x: x0, y: 680, width: 6, height: 240, fill: C.lime, opacity: 0 });
  const formula = s.text("frame = draw(timeline, time)", { x: 960, y: 878, size: 60, bold: true, fill: C.lime, opacity: 0 });

  s.caption("The script runs one time. It records a timeline.");
  s.play(sub.to({ opacity: 1 }, 0.4));
  s.play(...rows.map(row => row.to({ opacity: 1 }, 0.4)), ...blocks.map(node => node.to({ opacity: 1 }, 0.4)));
  s.play(...bars.map(bar => bar.to({ opacity: 1 }, 0.4)), ...marks.map(mark => mark.to({ opacity: 1 }, 0.4)));
  s.wait(1.2);

  s.caption("A frame is a function of the timeline and a time.");
  s.play(head.to({ opacity: 1 }, 0.3), formula.to({ opacity: 1 }, 0.4));
  const show = i => [shots[i].rim.to({ opacity: 1, scale: 1 }, 0.35, "easeOutCubic"), shots[i].edge.to({ opacity: 1, scale: 1 }, 0.35, "easeOutCubic"), shots[i].image.to({ opacity: 1, scale: 1 }, 0.35, "easeOutCubic")];
  const dim = i => [shots[i].edge.to({ opacity: 0 }, 0.3)];
  s.play(head.to({ x: times[0] }, 0.6));
  s.play(...show(0));
  s.wait(0.5);
  s.play(head.to({ x: times[1] }, 0.9), ...dim(0));
  s.play(...show(1));
  s.wait(0.5);
  s.play(head.to({ x: times[2] }, 0.9), ...dim(1));
  s.play(...show(2));
  s.wait(0.8);

  // The playhead goes back: each time is available with no playback of the times before it.
  s.caption("Thus Limelight can go to each time directly.");
  s.play(head.to({ x: times[0] }, 0.35, "easeOutCubic"), ...dim(2), shots[0].edge.to({ opacity: 1 }, 0.35));
  s.wait(0.5);
  s.play(head.to({ x: times[1] }, 0.35, "easeOutCubic"), ...dim(0), shots[1].edge.to({ opacity: 1 }, 0.35));
  s.wait(1.8);
  close(s);
});

// ---------------------------------------------------------------------------------------------------------------
scene("pipeline", s => {
  heading(s, "Limelight draws each frame");

  const y = 460, top = 290, bottom = 630;
  const lines = [
    growLine(s, 420, 500, y, C.line), growLine(s, 880, 960, y, C.line), growLine(s, 1340, 1385, y, C.line),
    growLine(s, 1385, 1430, top, C.line), growLine(s, 1385, 1430, bottom, C.line),
  ];
  const split = s.rect({ x: 1385, y, width: 6, height: bottom - top + 6, fill: C.line, scale: 0 });
  const heads = [arrowHead(s, 498, y, C.line), arrowHead(s, 958, y, C.line), arrowHead(s, 1428, top, C.line), arrowHead(s, 1428, bottom, C.line)];

  // The dots go along the lines. The boxes come after the dots in the script, thus a dot goes behind a box.
  const dot = s.ellipse({ x: 230, y, width: 30, height: 30, fill: C.lime, opacity: 0 });
  const dot2 = s.ellipse({ x: 1385, y, width: 30, height: 30, fill: C.lime, opacity: 0 });

  const box = (x, by, w, title, detail, color) => {
    const g = s.group({ x, y: by, scale: 0 });
    g.rect({ width: w, height: 170, fill: color });
    g.rect({ width: w - 10, height: 160, fill: C.panel });
    layer(g).text(title, { y: -30, size: 52, bold: true, fill: C.text });
    layer(g).text(detail, { y: 34, size: 36, fill: color });
    return g;
  };
  const script = box(230, y, 380, "Script", "JavaScript", C.cyan);
  const timeline = box(690, y, 380, "Timeline", "scenes and marks", C.cyan);
  const renderer = box(1150, y, 380, "Renderer", "SkiaSharp", C.lime);
  const mp4 = box(1650, top, 440, "Linear MP4", "ffmpeg encodes", C.warm);
  const live = box(1650, bottom, 440, "Live player", "plays a bundle", C.warm);
  const notes = [[230, "runs one time"], [690, "is data"], [1150, "draws each frame"]]
    .map(([x, text]) => s.text(text, { x, y: y + 130, size: 36, fill: C.muted, opacity: 0 }));
  const rule = s.text("The same timeline and the same time give the same pixels.", { x: 960, y: 840, size: 44, fill: C.text, opacity: 0 });

  const pop = g => g.to({ scale: 1 }, 0.4, "easeOutCubic");
  const showHead = i => heads[i].map(arm => arm.to({ opacity: 1 }, 0.3));

  s.caption("The script runs one time and records a timeline.");
  s.play(pop(script), notes[0].to({ opacity: 1 }, 0.4));
  s.play(lines[0].grow(), ...showHead(0));
  s.play(pop(timeline), notes[1].to({ opacity: 1 }, 0.4));
  s.wait(1.4);
  s.caption("The renderer draws each frame with SkiaSharp.");
  s.play(lines[1].grow(), ...showHead(1));
  s.play(pop(renderer), notes[2].to({ opacity: 1 }, 0.4));
  s.wait(1.6);
  s.caption("The frames go to two outputs.");
  s.play(lines[2].grow());
  s.play(split.to({ scale: 1 }, 0.3, "easeOutCubic"));
  s.play(lines[3].grow(), lines[4].grow(), ...showHead(2), ...showHead(3));
  s.play(pop(mp4), pop(live));
  s.wait(0.6);

  // One dot goes from the script to the renderer, then two dots go to the outputs.
  s.play(dot.to({ opacity: 1 }, 0.2));
  s.play(dot.to({ x: 690 }, 0.6));
  s.play(dot.to({ x: 1150 }, 0.6));
  s.play(dot.to({ x: 1385 }, 0.4, "linear"));
  s.play(dot2.to({ opacity: 1 }, 0));
  s.play(dot.to({ y: top }, 0.3, "linear"), dot2.to({ y: bottom }, 0.3, "linear"));
  s.play(dot.to({ x: 1650 }, 0.4, "linear"), dot2.to({ x: 1650 }, 0.4, "linear"));
  s.audio("assets/ding.m4a", { volume: 0.5 });
  s.play(mp4.to({ scale: 1.07 }, 0.2), live.to({ scale: 1.07 }, 0.2), dot.to({ opacity: 0 }, 0.2), dot2.to({ opacity: 0 }, 0.2));
  s.play(mp4.to({ scale: 1 }, 0.3), live.to({ scale: 1 }, 0.3));

  s.caption("ffmpeg only decodes assets and encodes the MP4.");
  s.play(rule.to({ opacity: 1 }, 0.5));
  s.wait(2.6);
  close(s);
});

// ---------------------------------------------------------------------------------------------------------------
scene("marks", s => {
  // The stars are an ambient video: in the live player, they continue while the playback waits at a mark.
  const sky = stars(s, 0);
  s.play(sky.to({ opacity: 0.4 }, 0.3));
  heading(s, "Marks and two clocks");

  const card = (x, title, detail, color) => {
    const g = s.group({ x, y: 320, rotationX: -90, opacity: 0 });
    g.rect({ width: 540, height: 190, fill: color });
    g.rect({ width: 530, height: 180, fill: C.panel });
    layer(g).text(title, { y: -34, size: 52, bold: true, fill: color });
    layer(g).text(detail, { y: 36, size: 38, fill: C.text });
    return g;
  };
  const cards = [
    card(340, "Hold mark", "Stop until Space", C.warm),
    card(960, "Loop mark", "Repeat until Space", C.cyan),
    card(1580, "Choice mark", "Go to a scene by a key", C.lime),
  ];

  // Two rows of segments show the two clocks.
  const count = 38, pitch = 35, x0 = 460, stop = 14;
  const row = (y, fill) => Array.from({ length: count }, (_, i) =>
    s.rect({ x: x0 + i * pitch, y, width: 27, height: 40, fill, opacity: 0.12 }));
  const labels = [left(s, "Timeline", 100, 620, { size: 40, fill: C.text, opacity: 0 }),
    left(s, "Elapsed clock", 100, 720, { size: 40, fill: C.text, opacity: 0 })];
  const timeline = row(620, C.lime), elapsed = row(720, C.cyan);
  timeline.concat(elapsed).forEach(segment => s.play(segment.to({ opacity: 0 }, 0)));
  const markX = x0 + stop * pitch - pitch / 2;
  const mark = s.rect({ x: markX, y: 620, width: 34, height: 34, rotation: 45, fill: C.warm, opacity: 0 });
  const markLabel = s.text("mark", { x: markX, y: 550, size: 36, fill: C.warm, opacity: 0 });
  const rule = s.text("Audio clips and ambient videos follow the elapsed clock.", { x: 960, y: 840, size: 44, fill: C.text, opacity: 0 });

  s.caption("A mark is a time where the playback waits for the presenter.");
  for (const c of cards) {
    s.play(c.to({ rotationX: 0, opacity: 1 }, 0.5, "easeOutCubic"));
    s.wait(0.5);
  }
  s.wait(1.2);

  s.caption("The live player has two clocks.");
  s.play(...labels.map(label => label.to({ opacity: 1 }, 0.4)),
    ...timeline.concat(elapsed).map(segment => segment.to({ opacity: 0.12 }, 0.4)));
  s.wait(0.8);
  const tick = 0.07;
  for (let i = 0; i < stop; i++)
    s.play(timeline[i].to({ opacity: 1 }, tick, "linear"), elapsed[i].to({ opacity: 1 }, tick, "linear"));

  s.caption("The timeline stops at a mark. The elapsed clock continues.");
  s.play(mark.to({ opacity: 1 }, 0.2), markLabel.to({ opacity: 1 }, 0.2));
  for (let i = stop; i < stop + 14; i++) s.play(elapsed[i].to({ opacity: 1 }, tick, "linear"));
  s.play(rule.to({ opacity: 1 }, 0.5));

  // A loop mark: the mark shows a pulse again and again until the presenter presses Space.
  s.loopUntilInput(() => {
    s.play(mark.to({ scale: 1.5 }, 0.6));
    s.play(mark.to({ scale: 1 }, 0.6));
  });

  // After the input, the two clocks continue together.
  s.caption("After the input, the two clocks continue together.");
  for (let i = 0; i < 10; i++)
    s.play(timeline[stop + i].to({ opacity: 1 }, tick, "linear"), elapsed[stop + 14 + i].to({ opacity: 1 }, tick, "linear"));
  s.wait(2.6);
  close(s);
});

// ---------------------------------------------------------------------------------------------------------------
scene("outputs", s => {
  heading(s, "Two outputs");

  const card = (x, color, title, commands, points, turn) => {
    const g = s.group({ x, y: 530, rotationY: turn, opacity: 0 });
    g.rect({ width: 840, height: 620, fill: color });
    g.rect({ width: 830, height: 610, fill: C.panel });
    left(layer(g), title, -360, -230, { size: 64, bold: true, fill: color });
    commands.forEach((command, i) => {
      layer(g).rect({ y: -130 + i * 80, width: 750, height: 66, fill: C.dark });
      left(layer(g), command, -350, -130 + i * 80, { size: 40, fill: C.lime });
    });
    const items = points.map((point, i) => [
      layer(g).rect({ x: -350, y: 70 + i * 76, width: 16, height: 16, fill: color, opacity: 0 }),
      left(layer(g), point, -320, 70 + i * 76, { size: 40, fill: C.text, opacity: 0 }),
    ]);
    return { g, items };
  };
  const mp4 = card(500, C.cyan, "Linear MP4", ["limelight render deck.js", "limelight captions deck.js"],
    ["Plays in all video players", "Plays the scenes in sequence", "Does not stop at a mark"], -60);
  const live = card(1420, C.lime, "Live presentation", ["limelight compile deck.js", "limelight package deck.js"],
    ["A bundle is one file", "The live player obeys the marks", "Needs no ffmpeg and no .NET"], 60);

  const reveal = card => {
    for (const item of card.items) {
      s.play(...item.map(node => node.to({ opacity: 1 }, 0.35)));
      s.wait(0.5);
    }
  };
  s.caption("The render command writes a linear MP4.");
  s.play(mp4.g.to({ rotationY: 0, opacity: 1 }, 0.6, "easeOutCubic"));
  reveal(mp4);
  s.wait(1);
  s.caption("The compile command writes a bundle for the live player.");
  s.play(live.g.to({ rotationY: 0, opacity: 1 }, 0.6, "easeOutCubic"));
  reveal(live);
  s.wait(0.8);
  s.caption("The package command writes a player for Windows, macOS or Linux.");
  s.wait(3);
  close(s);
});

// ---------------------------------------------------------------------------------------------------------------
scene("feedback", s => {
  heading(s, "An LLM examines its work");

  const xs = [340, 960, 1580], py = 470;
  const column = (i, command, detail, picture) => {
    const nodes = [
      s.text(command, { x: xs[i], y: 240, size: 40, bold: true, fill: C.lime, opacity: 0 }),
      s.rect({ x: xs[i], y: py, width: 552, height: 314, fill: C.line, opacity: 0 }),
      s.rect({ x: xs[i], y: py, width: 544, height: 306, fill: C.dark, opacity: 0 }),
      ...picture(xs[i]),
      s.text(detail, { x: xs[i], y: 680, size: 38, fill: C.text, opacity: 0 }),
    ];
    return () => s.play(...nodes.map(node => node.to({ opacity: 1 }, 0.5)));
  };
  const columns = [
    column(0, "limelight sheet", "Frames from the full timeline",
      x => [s.image("assets/explainer-sheet.png", { x, y: py, width: 520, opacity: 0 })]),
    column(1, "limelight frame --at 12.5", "One time at full size",
      x => [s.image("assets/explainer-script.png", { x, y: py, width: 544, height: 306, opacity: 0 })]),
    column(2, "limelight inspect --at 12.5", "The values of each node",
      x => ['"kind": "text",', '"text": "Hello",', '"x": 1500,  "y": 520,', '"opacity": 0'].map((line, n) =>
        left(s, line, x - 240, py - 105 + n * 70, { size: 38, fill: C.cyan, opacity: 0 }))),
  ];

  // The three steps of the loop, and a frame that goes from step to step.
  const sx = [400, 960, 1520], sy = 830;
  const cursor = s.rect({ x: sx[0], y: sy, width: 452, height: 92, fill: C.lime, opacity: 0 });
  const steps = ["Write the script", "Look at frames", "Correct the script"].map((text, i) => [
    s.rect({ x: sx[i], y: sy, width: 440, height: 80, fill: C.panel, opacity: 0 }),
    s.text(text, { x: sx[i], y: sy, size: 40, bold: true, fill: C.text, opacity: 0 }),
  ]).flat();
  const links = [growLine(s, 640, 730, sy, C.line), growLine(s, 1200, 1290, sy, C.line)];
  const heads = [arrowHead(s, 728, sy, C.line), arrowHead(s, 1288, sy, C.line)].flat();

  s.caption("An LLM cannot watch a video. It can look at frames.");
  s.wait(0.6);
  columns[0]();
  s.wait(1.4);
  columns[1]();
  s.wait(1.4);
  s.caption("It can also read the values of each node at a time.");
  columns[2]();
  s.wait(2.1);

  s.caption("These commands need no window. Each one runs the script again.");
  s.play(...steps.map(node => node.to({ opacity: 1 }, 0.4)), ...links.map(link => link.grow()),
    ...heads.map(arm => arm.to({ opacity: 1 }, 0.4)), cursor.to({ opacity: 1 }, 0.4));

  // The frame goes from step to step and back to the first step, until the presenter presses Space.
  s.loopUntilInput(() => {
    s.wait(0.5);
    s.play(cursor.to({ x: sx[1] }, 0.4));
    s.wait(0.5);
    s.play(cursor.to({ x: sx[2] }, 0.4));
    s.wait(0.5);
    s.play(cursor.to({ x: sx[0] }, 0.5));
  });
  s.wait(2.2);
  close(s);
});

// ---------------------------------------------------------------------------------------------------------------
scene("end", s => {
  const sky = stars(s, 0);
  const title = s.text("Limelight", { x: 960, y: 400, size: 180, bold: true, fill: C.lime, opacity: 0, scale: 0.9 });
  const line1 = s.text("The script is the source.", { x: 960, y: 580, size: 64, fill: C.text, opacity: 0 });
  const line2 = s.text("Limelight draws each frame.", { x: 960, y: 670, size: 64, fill: C.text, opacity: 0 });
  // This line names a key, thus it shows only in the live presentation and not in the MP4.
  const hint = s.text("Press R to start again.", { x: 960, y: 820, size: 38, fill: C.muted, opacity: 0, only: "live" });

  s.play(sky.to({ opacity: 0.45 }, 0.5));
  s.caption("One script makes a linear MP4 and a live presentation.");
  s.play(title.to({ opacity: 1, scale: 1 }, 0.7, "easeOutCubic"));
  s.play(line1.to({ opacity: 1 }, 0.5));
  s.play(line2.to({ opacity: 1 }, 0.5));
  s.wait(1);
  s.play(hint.to({ opacity: 1 }, 0.5));

  // A choice mark: in the live player, the R key goes to the first scene. The MP4 goes on to its end.
  s.choice({ r: "what" });
  s.wait(1.5);
  s.play(title.to({ opacity: 0 }, 0.8), line1.to({ opacity: 0 }, 0.8), line2.to({ opacity: 0 }, 0.8),
    hint.to({ opacity: 0 }, 0.8), sky.to({ opacity: 0 }, 0.8));
});
