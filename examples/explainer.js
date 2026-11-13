// An explainer: how Limelight works, in eight scenes.
// Each scene ends with a hold mark, thus the live player stops there until the presenter presses Space.
// The linear MP4 does not stop at a mark, thus each scene stays on the screen long enough to read it.
//
// The images assets/explainer-*.png are frames of this presentation. To make them again:
//   limelight frame examples/explainer.js --at 5.5,14,43 -o out/e.png  (then scale each PNG to 640 by 360)
//   limelight sheet examples/explainer.js --count 12 -o out/e.sheet.png (then keep the top part in the shape 16 to 9, and scale it to 1040 by 585)
presentation({ width: 1920, height: 1080, fps: 30, background: "#0d1320", fadeIn: 0.4, fadeOut: 0.4 });

const C = {
  dark: "#080c15", panel: "#1a2436", line: "#3a4a66",
  text: "#eef2f7", muted: "#9aa9bd", lime: "#b7f04a", cyan: "#5cc8ff", warm: "#ffb454",
};

const stars = (s, opacity) =>
  s.video("assets/space.mp4", { x: 960, y: 540, width: 1920, loop: true, ambient: true, opacity });

// The heading of a scene: a lime bar and a title at the top left.
const heading = (s, title) => {
  s.rect({ x: 105, y: 110, width: 10, height: 72, radius: 5, fill: C.lime });
  s.text(title, { x: 140, y: 110, size: 68, bold: true, align: "left", fill: C.text });
};

// A panel with round corners and an outline. The parent is a scene or a group.
const panel = (parent, width, height, stroke, options) =>
  parent.rect({ width, height, radius: 18, fill: C.panel, stroke, strokeWidth: 5, ...options });

// A group with a panel, a title in the color of the outline, and a line of detail.
const box = (s, x, y, width, title, detail, color, options) => {
  const g = s.group({ x, y, ...options });
  panel(g, width, 180, color);
  g.text(title, { y: -32, size: 52, bold: true, fill: color });
  g.text(detail, { y: 36, size: 38, fill: C.text });
  return g;
};

const diamond = (s, x, y, size, options) =>
  s.rect({ x, y, width: size, height: size, rotation: 45, radius: 4, fill: C.warm, ...options });

const show = (node, seconds = 0.4) => node.to({ opacity: 1 }, seconds);

// ---------------------------------------------------------------------------------------------------------------
scene("what", s => {
  stars(s, 0.45);
  s.audio("assets/tune.m4a", { loop: true, volume: 0.45, fadeIn: 1.5, fadeOut: 1.5 });

  const title = s.text("Limelight", { x: 960, y: 400, size: 220, bold: true, fill: C.lime, opacity: 0, scale: 0.85 });
  const line1 = s.text("A presentation from a script.", { x: 960, y: 620, size: 72, fill: C.text, opacity: 0 });
  const line2 = s.text("Not from a GUI.", { x: 960, y: 720, size: 72, fill: C.muted, opacity: 0 });

  s.wait(0.4);
  s.caption("Limelight makes a presentation from a JavaScript script.");
  s.play(title.to({ opacity: 1, scale: 1 }, 0.8, "easeOutCubic"));
  s.wait(0.3);
  s.play(line1.to({ opacity: 1, y: 600 }, 0.6, "easeOutCubic"));
  s.wait(1.6);
  s.caption("There is no GUI. The script is the source.");
  s.play(line2.to({ opacity: 1, y: 700 }, 0.6, "easeOutCubic"));
  s.wait(2.6);
  s.waitForInput();
});

// ---------------------------------------------------------------------------------------------------------------
scene("script", s => {
  heading(s, "A script describes the presentation");

  // The left side: the script text. A mark goes from line to line.
  const code = [
    'presentation({ width: 1920, height: 1080 });',
    'scene("intro", s => {',
    '  const t = s.text("Hello", { opacity: 0 });',
    '  s.play(t.to({ opacity: 1, y: 340 }, 0.8));',
    '  s.waitForInput();',
    '});',
  ];
  s.rect({ x: 600, y: 520, width: 1060, height: 560, radius: 18, fill: C.panel });
  s.text("deck.js", { x: 100, y: 290, size: 36, bold: true, align: "left", fill: C.muted });
  const codeText = s.text(code.join("\n"), { x: 100, y: 550, size: 38, mono: true, align: "left", lineHeight: 1.8, fill: C.text });
  const lineY = i => codeText.lineBox(i).y;
  const mark = s.rect({ x: 600, y: lineY(0), width: 1030, height: 62, radius: 8, fill: C.lime, opacity: 0 });

  // The right side: the picture that the script makes.
  const cx = 1500, cy = 470;
  const frame = s.rect({ x: cx, y: cy, width: 640, height: 360, radius: 12, fill: C.dark, stroke: C.lime, scale: 0 });
  const hello = s.text("Hello", { x: cx, y: cy + 50, size: 110, bold: true, fill: C.text, opacity: 0 });
  const pause = [-14, 14].map(dx => s.rect({ x: cx + 265 + dx, y: cy + 130, width: 14, height: 44, radius: 4, fill: C.warm, opacity: 0 }));
  const notes = ["A frame of 1920 by 1080", "A scene: intro", "A text node, not visible", "An animation of 0.8 s", "A hold mark"]
    .map(text => s.text(text, { x: cx, y: 720, size: 40, fill: C.cyan, opacity: 0 }));

  s.wait(0.6);
  s.caption("A script adds scenes, nodes and animations.");

  // The mark goes to a line, and the right side shows the effect of that line.
  const step = (i, seconds, ...effects) => {
    s.play(mark.to({ y: lineY(i), opacity: 0.18 }, 0.25), ...notes.map((note, n) => note.to({ opacity: n === i ? 1 : 0 }, 0.25)));
    s.play(...effects);
    s.wait(seconds);
  };
  step(0, 0.9, frame.to({ scale: 1 }, 0.4, "easeOutCubic"));
  step(1, 1.2);
  step(2, 1.4);
  s.caption("An animation changes the properties of a node.");
  step(3, 1.4, hello.to({ opacity: 1, y: cy }, 0.8, "easeOutCubic"));
  s.caption("A hold mark stops the playback until an input.");
  step(4, 1.0, ...pause.map(bar => show(bar, 0.3)));
  s.play(mark.to({ opacity: 0 }, 0.25));
  s.wait(2.2);
  s.waitForInput();
});

// ---------------------------------------------------------------------------------------------------------------
scene("timeline", s => {
  heading(s, "The script runs one time");
  s.text("It records a timeline: scenes, nodes, animations and marks.", { x: 100, y: 205, size: 44, align: "left", fill: C.muted });

  // The rows of the timeline. Each node of the timeline starts at an opacity of 0.
  const hidden = { opacity: 0 };
  const rows = [["scenes", 620], ["animations", 705], ["marks", 780]]
    .map(([name, y]) => s.text(name, { x: 100, y, size: 36, align: "left", fill: C.muted, ...hidden }));
  const blocks = [["what", 380, 400], ["script", 780, 480], ["pipeline", 1260, 540]].flatMap(([name, x, width]) => [
    s.rect({ x: x + width / 2, y: 620, width: width - 6, height: 64, radius: 10, fill: C.line, ...hidden }),
    s.text(name, { x: x + 20, y: 620, size: 36, align: "left", fill: C.text, ...hidden }),
  ]);
  const bars = [[400, 120], [560, 90], [800, 60], [880, 60], [960, 60], [1040, 130], [1280, 90], [1390, 90], [1500, 90], [1610, 160]]
    .map(([x, width]) => s.rect({ x: x + width / 2, y: 705, width, height: 22, radius: 11, fill: C.cyan, ...hidden }));
  const marks = [760, 1240, 1780].map(x => diamond(s, x, 780, 26, hidden));

  // Three frames above the timeline, and the playhead. The edge of a frame is lime while the playhead is at it.
  const times = [580, 1090, 1600];
  const shots = ["what", "script", "pipeline"].map((name, i) => {
    const g = s.group({ x: times[i], y: 410, scale: 0.8, ...hidden });
    const picture = g.image(`assets/explainer-${name}.png`, { width: 400, height: 225, radius: 8, stroke: C.lime, strokeWidth: 6 });
    return { pop: () => g.to({ opacity: 1, scale: 1 }, 0.35, "easeOutCubic"), edge: stroke => picture.to({ stroke }, 0.3) };
  });
  const head = s.line({ x1: 380, y1: 560, x2: 380, y2: 800, thickness: 6, fill: C.lime, ...hidden });
  const formula = s.text("frame = draw(timeline, time)", { x: 960, y: 878, size: 60, mono: true, bold: true, fill: C.lime, ...hidden });

  s.wait(0.5);
  s.caption("The script runs one time. It records a timeline.");
  s.play(...rows.map(row => show(row)), ...blocks.map(block => show(block)));
  s.stagger(0.05, ...bars.map(bar => show(bar, 0.3)), ...marks.map(mark => show(mark, 0.3)));
  s.wait(1.2);

  s.caption("A frame is a function of the timeline and a time.");
  s.play(show(head, 0.3), show(formula));
  s.play(head.to({ x: times[0] }, 0.6));
  s.play(shots[0].pop());
  s.wait(0.5);
  s.play(head.to({ x: times[1] }, 0.9), shots[0].edge(C.line));
  s.play(shots[1].pop());
  s.wait(0.5);
  s.play(head.to({ x: times[2] }, 0.9), shots[1].edge(C.line));
  s.play(shots[2].pop());
  s.wait(0.8);

  // The playhead goes back: each time is available with no playback of the times before it.
  s.caption("Thus Limelight can go to each time directly.");
  s.play(head.to({ x: times[0] }, 0.35, "easeOutCubic"), shots[2].edge(C.line), shots[0].edge(C.lime));
  s.wait(0.5);
  s.play(head.to({ x: times[1] }, 0.35, "easeOutCubic"), shots[0].edge(C.line), shots[1].edge(C.lime));
  s.wait(1.8);
  s.waitForInput();
});

// ---------------------------------------------------------------------------------------------------------------
scene("pipeline", s => {
  heading(s, "Limelight draws each frame");

  const y = 460, ends = [290, 630];
  const arrow = (x1, y1, x2, y2) => s.line({ x1, y1, x2, y2, thickness: 6, arrow: true, fill: C.line, progress: 0 });
  const grow = line => line.to({ progress: 1 }, 0.3, "easeOutCubic");
  const toTimeline = arrow(400, y, 472, y), toRenderer = arrow(840, y, 912, y);
  // An arrow to an output goes right, then up or down, then right. It stops before the outline of the output box.
  const turn = 1365;
  const toOutputs = ends.map(end => s.line({ points: [[1280, y], [turn, y], [turn, end], [1438, end]], thickness: 6, arrow: true, fill: C.line, progress: 0 }));

  // Two dots go along the arrows as one, then each dot goes to one output.
  // The boxes come after the dots in the script, thus a dot goes behind a box.
  const dots = ends.map(() => s.ellipse({ x: 220, y, width: 30, height: 30, fill: C.lime, opacity: 0 }));
  const move = (x, seconds, toEnd) => s.play(...dots.map((dot, i) => dot.to({ x, y: toEnd ? ends[i] : y }, seconds, "linear")));

  const small = { scale: 0 };
  const script = box(s, 220, y, 360, "Script", "JavaScript", C.cyan, small);
  const timeline = box(s, 660, y, 360, "Timeline", "scenes and marks", C.cyan, small);
  const renderer = box(s, 1100, y, 360, "Renderer", "SkiaSharp", C.lime, small);
  const outputs = [box(s, 1660, ends[0], 420, "Linear MP4", "ffmpeg encodes", C.warm, small),
    box(s, 1660, ends[1], 420, "Live player", "plays a bundle", C.warm, small)];
  const notes = [[220, "runs one time"], [660, "is data"], [1100, "draws each frame"]]
    .map(([x, text]) => s.text(text, { x, y: y + 135, size: 36, fill: C.muted, opacity: 0 }));
  const rule = s.text("The same timeline and the same time give the same pixels.", { x: 960, y: 840, size: 44, fill: C.text, opacity: 0 });

  const pop = g => g.to({ scale: 1 }, 0.4, "easeOutCubic");

  s.wait(0.5);
  s.caption("The script runs one time and records a timeline.");
  s.play(pop(script), show(notes[0]));
  s.play(grow(toTimeline));
  s.play(pop(timeline), show(notes[1]));
  s.wait(1.4);
  s.caption("The renderer draws each frame with SkiaSharp.");
  s.play(grow(toRenderer));
  s.play(pop(renderer), show(notes[2]));
  s.wait(1.6);
  s.caption("The frames go to two outputs.");
  s.play(...toOutputs.map(line => line.to({ progress: 1 }, 0.5, "easeOutCubic")));
  s.stagger(0.15, ...outputs.map(pop));
  s.wait(0.8);

  s.play(...dots.map(dot => show(dot, 0.2)));
  move(660, 0.6);
  move(1100, 0.6);
  move(turn, 0.35);
  move(turn, 0.3, true);
  move(1660, 0.4, true);
  s.audio("assets/ding.m4a", { volume: 0.5 });
  s.play(...outputs.map(g => g.to({ scale: 1.07 }, 0.2)), ...dots.map(dot => dot.to({ opacity: 0 }, 0.2)));
  s.play(...outputs.map(g => g.to({ scale: 1 }, 0.3)));

  s.caption("ffmpeg only decodes assets and encodes the MP4.");
  s.play(show(rule, 0.5));
  s.wait(2.6);
  s.waitForInput();
});

// ---------------------------------------------------------------------------------------------------------------
scene("marks", s => {
  // The stars are an ambient video: in the live player, they continue while the playback waits at a mark.
  stars(s, 0.4);
  heading(s, "Marks and two clocks");

  const cards = [
    [340, "Hold mark", "Stop until Space", C.warm],
    [960, "Loop mark", "Repeat until Space", C.cyan],
    [1580, "Choice mark", "Go to a scene by a key", C.lime],
  ].map(([x, title, detail, color]) => box(s, x, 320, 540, title, detail, color, { rotationX: -90, opacity: 0 }));

  // Each clock is a bar that grows on a track. The length of a bar is a part of the track, from 0 to 1.
  const x0 = 440, length = 1340, stop = 0.36;
  const clock = (name, y, fill) => {
    const bar = options => s.line({ x1: x0, y1: y, x2: x0 + length, y2: y, thickness: 40, fill, ...options });
    const label = s.text(name, { x: 100, y, size: 40, align: "left", fill: C.text, opacity: 0 });
    const track = bar({ opacity: 0 }), value = bar({ progress: 0 });
    return { appear: [show(label), track.to({ opacity: 0.14 }, 0.4)], to: (progress, seconds) => value.to({ progress }, seconds, "linear") };
  };
  const timeline = clock("Timeline", 620, C.lime), elapsed = clock("Elapsed clock", 720, C.cyan);
  const mark = diamond(s, x0 + length * stop, 620, 36, { opacity: 0 });
  const markLabel = s.text("mark", { x: x0 + length * stop, y: 550, size: 36, fill: C.warm, opacity: 0 });
  const rule = s.text("Audio clips and ambient videos follow the elapsed clock.", { x: 960, y: 840, size: 44, fill: C.text, opacity: 0 });

  s.wait(0.6);
  s.caption("A mark is a time where the playback waits for the presenter.");
  s.stagger(1, ...cards.map(card => card.to({ rotationX: 0, opacity: 1 }, 0.5, "easeOutCubic")));
  s.wait(1.6);

  s.caption("The live player has two clocks.");
  s.play(...timeline.appear, ...elapsed.appear);
  s.wait(0.8);
  s.play(timeline.to(stop, 1), elapsed.to(stop, 1));

  s.caption("The timeline stops at a mark. The elapsed clock continues.");
  s.play(show(mark, 0.2), show(markLabel, 0.2), elapsed.to(0.72, 1), show(rule, 0.5).delay(1));
  s.wait(0.3);

  // A loop mark: the mark shows a pulse again and again until the presenter presses Space.
  s.loopUntilInput(() => {
    s.play(mark.to({ scale: 1.5 }, 0.6));
    s.play(mark.to({ scale: 1 }, 0.6));
  });

  s.caption("After the input, the two clocks continue together.");
  s.play(timeline.to(0.64, 0.8), elapsed.to(1, 0.8));
  s.wait(2.6);
  s.waitForInput();
});

// ---------------------------------------------------------------------------------------------------------------
scene("outputs", s => {
  heading(s, "Two outputs");

  // A card has a title, two commands in the monospace typeface, and three points that show one after the other.
  const card = (x, color, title, commands, points, turn) => {
    const g = s.group({ x, y: 530, rotationY: turn, opacity: 0 });
    panel(g, 840, 620, color);
    g.text(title, { x: -360, y: -230, size: 64, bold: true, align: "left", fill: color });
    g.rect({ y: -90, width: 750, height: 160, radius: 12, fill: C.dark });
    g.text(commands, { x: -345, y: -90, size: 40, mono: true, align: "left", lineHeight: 1.7, fill: C.lime });
    // The dot and the text of a point start together as one step of the stagger.
    const rows = points.map((point, i) => [
      g.ellipse({ x: -350, y: 70 + i * 76, width: 16, height: 16, fill: color, opacity: 0 }),
      g.text(point, { x: -320, y: 70 + i * 76, size: 40, align: "left", fill: C.text, opacity: 0 }),
    ]);
    return () => {
      s.play(g.to({ rotationY: 0, opacity: 1 }, 0.6, "easeOutCubic"));
      s.stagger(0.85, ...rows.map(row => row.map(node => show(node, 0.35))));
    };
  };
  const mp4 = card(500, C.cyan, "Linear MP4", "limelight render deck.js\nlimelight captions deck.js",
    ["Plays in all video players", "Plays the scenes in sequence", "Does not stop at a mark"], -60);
  const live = card(1420, C.lime, "Live presentation", "limelight compile deck.js\nlimelight package deck.js",
    ["A bundle is one file", "The live player obeys the marks", "Needs no ffmpeg and no .NET"], 60);

  s.wait(0.5);
  s.caption("The render command writes a linear MP4.");
  mp4();
  s.wait(1.5);
  s.caption("The compile command writes a bundle for the live player.");
  live();
  s.wait(1.3);
  s.caption("The package command writes a player\nfor Windows, macOS or Linux.");
  s.wait(3);
  s.waitForInput();
});

// ---------------------------------------------------------------------------------------------------------------
scene("feedback", s => {
  heading(s, "An LLM examines its work");

  // A column: a command, a picture of its output in a frame, and a line of detail.
  const column = (x, command, detail, picture) => {
    const g = s.group({ x, y: 470, opacity: 0 });
    g.text(command, { y: -225, size: 36, mono: true, bold: true, fill: C.lime });
    g.rect({ width: 584, height: 314, radius: 10, fill: C.dark, stroke: C.line });
    picture(g);
    g.text(detail, { y: 210, size: 38, fill: C.text });
    return show(g, 0.5);
  };
  const columns = [
    column(340, "limelight sheet", "Frames from the full timeline",
      g => g.image("assets/explainer-sheet.png", { width: 520 })),
    column(960, "limelight frame --at 14", "One time at full size",
      g => g.image("assets/explainer-script.png", { width: 544, height: 306 })),
    column(1580, "limelight inspect --at 14", "The values of each node",
      g => g.text('"kind": "text",\n"text": "Hello",\n"x": 1500, "y": 470,\n"opacity": 1', { x: -235, size: 36, mono: true, align: "left", lineHeight: 1.8, fill: C.cyan })),
  ];

  // The three steps of the loop, and an outline that goes from step to step.
  const xs = [400, 960, 1520], y = 830, hidden = { opacity: 0 };
  const steps = ["Write the script", "Look at frames", "Correct the script"].flatMap((text, i) => [
    s.rect({ x: xs[i], y, width: 440, height: 84, radius: 14, fill: C.panel, ...hidden }),
    s.text(text, { x: xs[i], y, size: 40, bold: true, fill: C.text, ...hidden }),
  ]);
  const links = [[630, 730], [1190, 1290]].map(([x1, x2]) => s.line({ x1, y1: y, x2, y2: y, thickness: 6, arrow: true, fill: C.line, progress: 0 }));
  const cursor = s.rect({ x: xs[0], y, width: 440, height: 84, radius: 14, fill: "none", stroke: C.lime, strokeWidth: 6, ...hidden });

  s.wait(0.6);
  s.caption("An LLM cannot watch a video. It can look at frames.");
  s.wait(0.5);
  s.play(columns[0]);
  s.wait(1.4);
  s.play(columns[1]);
  s.wait(1.4);
  s.caption("It can also read the values of each node at a time.");
  s.play(columns[2]);
  s.wait(2.1);

  s.caption("These commands need no window.");
  s.play(...steps.map(node => show(node)), ...links.map(link => link.to({ progress: 1 }, 0.4)), show(cursor));

  // The outline goes from step to step and back to the first step, until the presenter presses Space.
  s.loopUntilInput(() => {
    s.wait(0.5);
    s.play(cursor.to({ x: xs[1] }, 0.4));
    s.wait(0.5);
    s.play(cursor.to({ x: xs[2] }, 0.4));
    s.wait(0.5);
    s.play(cursor.to({ x: xs[0] }, 0.5));
  });
  s.caption("Each command runs the script again.");
  s.wait(2.2);
  s.waitForInput();
});

// ---------------------------------------------------------------------------------------------------------------
scene("end", { fadeIn: 0.5, fadeOut: 0.8 }, s => {
  stars(s, 0.45);
  const title = s.text("Limelight", { x: 960, y: 400, size: 180, bold: true, fill: C.lime, opacity: 0, scale: 0.9 });
  const lines = s.text("The script is the source.\nLimelight draws each frame.", { x: 960, y: 625, size: 64, lineHeight: 1.4, fill: C.text, opacity: 0 });
  // This line names a key, thus it shows only in the live presentation and not in the MP4.
  const hint = s.text("Press R to start again.", { x: 960, y: 820, size: 38, fill: C.muted, opacity: 0, only: "live" });

  s.wait(0.5);
  s.caption("One script makes a linear MP4 and a live presentation.");
  s.play(title.to({ opacity: 1, scale: 1 }, 0.7, "easeOutCubic"));
  s.play(show(lines, 0.8));
  s.wait(1.2);
  s.play(show(hint, 0.5));

  // A choice mark: in the live player, the R key goes to the first scene. The MP4 goes on to its end.
  s.choice({ r: "what" });
  s.wait(1.5);
});
