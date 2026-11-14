// The library of parts of Limelight. A script imports it:
//   import { start, titleScene, listScene, codeScene, imageScene, tableScene, diagramScene, chartScene } from "limelight/parts";
// A scene function adds one full scene. A part function adds nodes to a scene or to a container.

/** The colors and the sizes of all parts. Change it with useTheme(). */
export const theme = {
  background: ["#0b1020", "#1b2a4a"],
  panel: ["#24365a", "#141d33"],
  text: "#ffffff",
  dim: "#9fb3c8",
  accent: "#b7f04a",
  second: "#3fa7d6",
  code: "#d6deeb",
  title: 150,
  heading: 68,
  body: 46,
  small: 34,
  codeSize: 34,
  fade: 0.4,
};

/** Changes values of the theme. Call it before start(). */
export function useTheme(changes) {
  Object.assign(theme, changes);
}

/** Starts a presentation of 1920 by 1080 with the background and the scene fades of the theme. */
export function start(options = {}) {
  presentation({ width: 1920, height: 1080, fps: 30, background: theme.background, fadeIn: theme.fade, fadeOut: theme.fade, ...options });
}

const show = (node, seconds = 0.4) => node.to({ opacity: 1 }, seconds);
// A frame that is wider than it is high has its content side by side. A tall frame has it one below the other.
const wide = s => s.width >= s.height;
// A frame has the space for a note beside a block of code or an image only if it is wide enough.
const sideBySide = s => s.width >= 1600;
// The width of the frame that content can use, with a margin on the two sides.
const room = s => s.width - 240;
// The length of the longest of some texts, in characters.
const longest = texts => Math.max(1, ...texts.map(text => String(text).length));
// The time that an audience needs to read texts: one second for each three words, and two seconds or more.
const reading = (...texts) => Math.max(2, texts.join(" ").split(/\s+/).filter(Boolean).length / 3);
const colorOf = i => (i % 2 === 0 ? theme.accent : theme.second);
const panelLook = (color, more = {}) => ({ gradient: theme.panel, radius: 24, shadow: { y: 16, blur: 40 }, ...(color ? { stroke: color, strokeWidth: 3 } : {}), ...more });

/** Adds a heading at the top left of a scene, with a bar in the accent color. It does not follow the camera. */
export function heading(s, text) {
  s.rect({ x: 104, y: 120, width: 10, height: 76, radius: 5, fill: theme.accent, fixed: true });
  return s.text(text, { x: 136, y: 120, size: theme.heading, bold: true, align: "left", fill: theme.text, fixed: true, width: s.width - 240 });
}

/** Adds a list of points to a scene or a container. Returns the container and one animation for each point. */
export function list(parent, items, options = {}) {
  const animations = [];
  const group = parent.column({ gap: options.gap ?? 34, align: "start", ...options }, column => {
    items.forEach((item, i) => {
      column.row({ gap: 26, align: "start" }, row => {
        // A column around the dot puts the dot at the height of the first line of the text.
        const dot = row.column({ padding: 0, height: theme.body * 1.25, justify: "center", opacity: 0 }, c => c.ellipse({ width: 20, height: 20, fill: colorOf(i) }));
        const text = row.text(item, { size: theme.body, fill: theme.text, align: "left", width: options.textWidth ?? Math.min(1400, (parent.width ?? 1920) - 420), opacity: 0 });
        animations.push([show(dot, 0.3), show(text, 0.4)]);
      });
    });
  });
  return { group, animations };
}

/** Adds a block of code with syntax colors on a panel. Returns the container and the code node. */
export function codeBlock(parent, code, options = {}) {
  let node;
  // The width is the width where a line of code goes on to a new line. The panel is as wide as its code.
  const { width, ...look } = options;
  const group = parent.column({ padding: 40, gap: 22, align: "start", background: panelLook(null), ...look }, column => {
    if (options.title) column.text(options.title, { size: theme.small, bold: true, fill: theme.dim });
    node = column.code(code, { size: options.size ?? theme.codeSize, language: options.language ?? "js", fill: theme.code, ...(width ? { width } : {}) });
  });
  return { group, code: node };
}

/**
 * Adds a table. The rows are lists of texts, and the first row is the header. A cell that is too wide goes on to a new line.
 * Returns the container and one animation for each row. The options have header: false for a table with no header, and cellWidth.
 */
export function table(parent, rows, options = {}) {
  const columns = Math.max(...rows.map(row => row.length));
  const gap = options.gap ?? 70;
  const size = theme.small + 6;
  const widest = options.cellWidth ?? Math.min(520, Math.floor((Math.min(1560, (parent.width ?? 1920) - 300) - (columns - 1) * gap) / columns));
  // A column is as wide as its longest text, up to the widest cell. A letter is about 0.56 of the text size wide.
  const widths = Array.from({ length: columns }, (_, column) =>
    Math.min(widest, Math.max(120, Math.ceil(Math.max(...rows.map(row => String(row[column] ?? "").length)) * size * 0.56))));
  const animations = [];
  const group = parent.grid({ columns, gap, align: "start", ...options }, grid => {
    rows.forEach((row, index) => {
      const header = index === 0 && options.header !== false;
      const cells = [];
      for (let column = 0; column < columns; column++) {
        // A row with a fixed width puts the text at the left edge of its column.
        grid.row({ width: widths[column], justify: "start", align: "start" }, cell => {
          cells.push(cell.text(String(row[column] ?? ""), {
            size: header ? size + 2 : size, bold: header, fill: header ? theme.accent : theme.text, align: "left", width: widths[column], opacity: 0,
          }));
        });
      }
      animations.push(cells.map(cell => show(cell, 0.4)));
    });
  });
  return { group, animations };
}

/** Adds a card: a panel with a title and a text. Returns the container. */
export function card(parent, title, text, options = {}) {
  const color = options.color ?? theme.accent;
  return parent.column({ padding: 40, gap: 18, align: "start", background: panelLook(color), ...options }, column => {
    column.text(title, { size: theme.body + 10, bold: true, fill: color });
    if (text) column.text(text, { size: theme.small, fill: theme.text, align: "left", width: options.textWidth ?? 380 });
  });
}

/**
 * Adds a diagram: boxes in a grid, and arrows between them. A box is { id, title, text }, and a link is a list of two ids.
 * An arrow goes from the edge of a box to the nearest edge of the other box, with a corner if the boxes are in different rows and columns.
 * Returns the boxes by id, and the animations: one for each box, then one for each arrow.
 */
export function diagram(s, options) {
  const boxes = {};
  // A tall frame has two columns of boxes, with less space between them.
  const columns = options.columns ?? (wide(s) ? options.boxes.length : Math.min(2, options.boxes.length));
  const gap = options.gap ?? (wide(s) ? 150 : 90);
  const textWidth = options.textWidth ?? Math.min(320, Math.floor((room(s) - (columns - 1) * gap) / columns) - 86);
  s.grid({ x: options.x ?? s.width / 2, y: options.y ?? s.height / 2 + 40, columns, gap }, grid => {
    options.boxes.forEach((box, i) => {
      boxes[box.id] = card(grid, box.title, box.text, { color: colorOf(i), opacity: 0, textWidth });
    });
  });
  const space = 12;
  const lines = (options.links ?? []).map(([from, to]) => {
    const a = boxes[from].sceneBox(), b = boxes[to].sceneBox();
    const sameRow = Math.abs(a.y - b.y) < 1, sameColumn = Math.abs(a.x - b.x) < 1;
    const side = b.x > a.x ? 1 : -1, down = b.y > a.y ? 1 : -1;
    let points;
    if (sameRow) points = [[a.x + side * a.width / 2, a.y], [b.x - side * (b.width / 2 + space), b.y]];
    else if (sameColumn) points = [[a.x, a.y + down * a.height / 2], [b.x, b.y - down * (b.height / 2 + space)]];
    else {
      // The arrow leaves the first box at its bottom or its top, goes to the level between the rows, then to the other box.
      const level = (a.y + down * a.height / 2 + b.y - down * b.height / 2) / 2;
      points = [[a.x, a.y + down * a.height / 2], [a.x, level], [b.x, level], [b.x, b.y - down * (b.height / 2 + space)]];
    }
    return s.line({ points, thickness: 6, arrow: true, fill: theme.dim, progress: 0 });
  });
  const animations = [...options.boxes.map(box => show(boxes[box.id], 0.4)), ...lines.map(line => line.to({ progress: 1 }, 0.5))];
  return { boxes, lines, animations };
}

/**
 * Adds a bar chart to a scene or a container. The data is a list of { label, value }.
 * Returns the container and one animation for each bar: the bar grows from the bottom and its value shows.
 */
export function barChart(parent, data, options = {}) {
  const height = options.height ?? 520, barWidth = options.barWidth ?? 170;
  const most = Math.max(...data.map(d => d.value));
  const animations = [];
  const group = parent.row({ gap: options.gap ?? 90, align: "end", ...options }, row => {
    data.forEach((d, i) => {
      row.column({ gap: 16 }, column => {
        const full = Math.max(8, height * d.value / most);
        const value = column.text(String(d.value), { size: theme.small, bold: true, fill: theme.text, opacity: 0 });
        // A box of the full height holds the bar, thus the layout does not change while the bar grows.
        let bar;
        column.column({ width: barWidth, height: full, justify: "end" }, box => {
          bar = box.rect({ width: barWidth, height: 0, radius: 10, anchor: "bottom", gradient: [colorOf(i), theme.panel[0]] });
        });
        column.text(d.label, { size: theme.small, fill: theme.dim });
        animations.push([bar.to({ height: full }, 0.7, "easeOutCubic"), show(value, 0.4).delay(0.4)]);
      });
    });
  });
  return { group, animations };
}

/**
 * Adds a line chart to a scene. The data is a list of { label, value }, and the options give the x and the y of the
 * center, the width and the height. Returns the animations: the line grows, then the dots and the labels show.
 */
export function lineChart(s, data, options = {}) {
  const width = options.width ?? Math.min(1200, room(s) - 60), height = options.height ?? 460;
  const x0 = (options.x ?? s.width / 2) - width / 2, y0 = (options.y ?? s.height / 2 + 60) + height / 2;
  const most = Math.max(...data.map(d => d.value)), least = Math.min(0, ...data.map(d => d.value));
  const points = data.map((d, i) => [x0 + width * i / Math.max(1, data.length - 1), y0 - height * (d.value - least) / (most - least || 1)]);
  s.line({ x1: x0, y1: y0, x2: x0 + width, y2: y0, thickness: 3, fill: theme.dim });
  const line = s.line({ points, thickness: 8, fill: theme.accent, progress: 0 });
  const marks = data.map((d, i) => {
    const dot = s.ellipse({ x: points[i][0], y: points[i][1], width: 26, height: 26, fill: theme.second, stroke: theme.text, strokeWidth: 4, scale: 0 });
    const value = s.text(String(d.value), { x: points[i][0], y: points[i][1] - 48, size: theme.small, bold: true, fill: theme.text, opacity: 0 });
    s.text(d.label, { x: points[i][0], y: y0 + 46, size: theme.small, fill: theme.dim });
    return [dot.to({ scale: 1 }, 0.3, "easeOutCubic"), show(value, 0.3)];
  });
  return { line, animations: [line.to({ progress: 1 }, 1.2), ...marks] };
}

// The width of each bar and the space between two bars, thus all the bars of a chart go into the frame.
const bars = (s, count) => {
  const gap = Math.min(90, Math.floor(room(s) / count * 0.3));
  return { gap, barWidth: Math.min(170, Math.floor((room(s) - (count - 1) * gap) / count)) };
};

// Each scene function accepts the option presenterNote: a note that only the presenter view shows.
const presenterNote = (s, options) => {
  if (options.presenterNote) s.note(options.presenterNote);
};

/** Adds a scene with a large title and a line of text. */
export function titleScene(name, title, subtitle, options = {}) {
  scene(name, { title }, s => {
    presenterNote(s, options);
    let titleNode, rule, subtitleNode;
    s.column({ x: s.width / 2, y: s.height / 2, gap: 36 }, column => {
      // The title becomes smaller if its longest word does not go into the frame. A bold letter is about 0.62 of the text size wide.
      const size = Math.min(theme.title, Math.floor(room(s) / (longest(title.split(/\s+/)) * 0.62)));
      titleNode = column.text(title, { size, bold: true, gradient: [theme.accent, theme.second], gradientAngle: 0, opacity: 0, blur: 24, width: room(s) });
      rule = column.rect({ width: 0, height: 6, radius: 3, fill: theme.second });
      if (subtitle) subtitleNode = column.text(subtitle, { size: theme.body, fill: theme.dim, opacity: 0, width: room(s) });
    });
    s.play(titleNode.to({ opacity: 1, blur: 0 }, 0.8, "easeOutCubic"));
    s.play(rule.to({ width: Math.min(520, room(s) / 2) }, 0.5), ...(subtitleNode ? [show(subtitleNode, 0.5).delay(0.2)] : []));
    s.wait(1.5);
    s.waitForInput();
  });
}

/** Adds a scene with a heading and a list of points that come in one after the other. */
export function listScene(name, title, items, options = {}) {
  scene(name, { title }, s => {
    presenterNote(s, options);
    heading(s, title);
    const { animations } = list(s, items, { x: 140, y: s.height / 2 + 60, anchor: "left" });
    s.wait(0.4);
    s.stagger(0.5, ...animations);
    s.wait(reading(title, ...items));
    s.waitForInput();
  });
}

/** Adds a scene with a heading and a block of code. The options are the language and a note beside the code. */
export function codeScene(name, title, code, options = {}) {
  scene(name, { title }, s => {
    presenterNote(s, options);
    heading(s, title);
    let block, note;
    // In a wide frame the note is beside the code. In a tall frame it is below the code.
    const beside = sideBySide(s) && options.note;
    const noteWidth = beside ? 520 : room(s);
    // The code becomes smaller if its longest line does not go into the frame, down to the smallest size that an
    // audience can read. A line that is still too long goes on to a new line. A letter of code is 0.6 of the text size wide.
    const space = (beside ? room(s) - noteWidth - 70 : room(s)) - 80;
    const size = Math.max(26, Math.min(theme.codeSize, Math.floor(space / (longest(code.split("\n")) * 0.6))));
    s[beside ? "row" : "column"]({ x: s.width / 2, y: s.height / 2 + 60, gap: 70 }, row => {
      block = codeBlock(row, code, { language: options.language, opacity: 0, size, width: space });
      if (options.note) note = row.text(options.note, { size: theme.body, fill: theme.text, align: "left", width: noteWidth, opacity: 0 });
    });
    s.play(show(block.group, 0.5));
    if (note) s.play(show(note, 0.5));
    s.wait(Math.max(2.5, reading(title, options.note ?? "", code)));
    s.waitForInput();
  });
}

/** Adds a scene with a heading and an image. The image becomes smaller if it does not go into the area below the heading. The options have a note beside the image. */
export function imageScene(name, title, path, options = {}) {
  scene(name, { title }, s => {
    presenterNote(s, options);
    heading(s, title);
    let image, note;
    // In a wide frame the note is beside the image. In a tall frame it is below the image.
    const beside = sideBySide(s) && options.note;
    const width = beside ? room(s) - 590 : room(s), height = s.height - 320 - (options.note && !beside ? 320 : 0);
    s[beside ? "row" : "column"]({ x: s.width / 2, y: s.height / 2 + 70, gap: 70 }, row => {
      // The first image gives the size of the file. The row then gets the image at the size that goes into the area.
      const size = s.image(path, { x: -10000, y: -10000, opacity: 0 }).box();
      const scale = Math.min(1, width / size.width, height / size.height);
      image = row.image(path, { width: size.width * scale, height: size.height * scale, radius: 16, opacity: 0 });
      if (options.note) note = row.text(options.note, { size: theme.body, fill: theme.text, align: "left", width: beside ? 520 : room(s), opacity: 0 });
    });
    s.play(show(image, 0.5));
    if (note) s.play(show(note, 0.5));
    s.wait(Math.max(2.5, reading(title, options.note ?? "")));
    s.waitForInput();
  });
}

/** Adds a scene with a heading and a table. The rows are lists of texts, and the first row is the header. */
export function tableScene(name, title, rows, options = {}) {
  scene(name, { title }, s => {
    presenterNote(s, options);
    heading(s, title);
    const { animations } = table(s, rows, { x: s.width / 2, y: s.height / 2 + 60, ...options });
    s.wait(0.4);
    s.stagger(0.3, ...animations);
    s.wait(reading(title, ...rows.flat().map(String)));
    s.waitForInput();
  });
}

/** Adds a scene with a heading and a diagram. See diagram() for the boxes and the links. */
export function diagramScene(name, title, boxes, links, options = {}) {
  scene(name, { title }, s => {
    presenterNote(s, options);
    heading(s, title);
    const { animations } = diagram(s, { boxes, links, ...options });
    s.wait(0.4);
    s.stagger(0.35, ...animations);
    s.wait(reading(title, ...boxes.flatMap(box => [box.title, box.text ?? ""])));
    s.waitForInput();
  });
}

/** Adds a scene with a heading and a chart. The options have kind: "bar" (the default) or "line". */
export function chartScene(name, title, data, options = {}) {
  scene(name, { title }, s => {
    presenterNote(s, options);
    heading(s, title);
    const { animations } = options.kind === "line"
      ? lineChart(s, data, options)
      : barChart(s, data, { x: s.width / 2, y: s.height / 2 + 60, ...bars(s, data.length), ...options });
    s.wait(0.4);
    s.stagger(0.25, ...animations);
    s.wait(2);
    s.waitForInput();
  });
}

/**
 * Adds an avatar to a scene: a character whose mouth follows the voice of each say() call of the scene, and whose
 * eyes blink. With no pictures, the avatar is a mascot from shapes in the accent color of the theme. With the
 * options body, mouth and eyes, it is the pictures of the author: the body is one picture, the mouth is a list of
 * pictures from closed to open, and the eyes are a list of two pictures, open and closed. All the pictures have
 * the same size, and each one is a layer of the character.
 * Returns the group of the avatar, and functions that make animations: look, wave, hop, point and rest.
 */
export function avatar(s, options = {}) {
  const height = options.height ?? 400;
  const group = s.group({ x: options.x ?? 260, y: options.y ?? s.height - height / 2 - 120, scale: height / 400, opacity: options.opacity ?? 1, layer: options.layer ?? 0 });

  if (options.body) {
    // The layers of the author. The mouth shows the picture for the loudness, and the eyes show the closed picture in a blink.
    group.image(options.body, { height: 400 });
    const eyes = options.eyes ? group.sprite(options.eyes, { height: 400 }) : null;
    const mouth = options.mouth ? group.sprite(options.mouth, { height: 400 }) : null;
    if (mouth) s.voice(mouth, { frame: [0, options.mouth.length - 1] });
    if (eyes && options.eyes.length > 1) s.pulse(eyes, { frame: 1 }, { every: [2.2, 5.5], seconds: 0.18, easing: "linear", seed: options.seed ?? 1 });
    const hop = (pixels = 60) => s.sequence(group.to({ y: (options.y ?? s.height - height / 2 - 120) - pixels }, 0.22, "easeOutCubic"), group.to({ y: options.y ?? s.height - height / 2 - 120 }, 0.4, "easeOutBounce"));
    return { group, hop };
  }

  const color = options.color ?? theme.accent, dark = options.dark ?? "#16210c", light = "#ffffff";
  group.ellipse({ y: 196, width: 250, height: 34, fill: "#000000", opacity: 0.3 });
  [-62, 62].forEach(x => group.ellipse({ x, y: 176, width: 96, height: 46, fill: dark }));

  // Each arm is a group at the shoulder, thus the arm turns around the shoulder.
  const arm = side => {
    const shoulder = group.group({ x: side * 132, y: 30, rotation: side * -18 });
    shoulder.line({ x1: 0, y1: 0, x2: 0, y2: 84, thickness: 26, fill: dark });
    return shoulder;
  };
  const left = arm(-1), right = arm(1);

  // The lamp on the head gives the mascot its name: it is the limelight.
  group.line({ x1: 0, y1: -128, x2: 0, y2: -176, thickness: 10, fill: dark });
  group.ellipse({ y: -190, width: 44, height: 44, fill: "#fff3a6", stroke: dark, strokeWidth: 6 });

  const body = group.rect({ y: 20, width: 260, height: 300, radius: 124, gradient: [color, "#6fae2a"], stroke: dark, strokeWidth: 6 });
  group.ellipse({ x: -52, y: -52, width: 110, height: 70, fill: light, opacity: 0.18 });
  [-78, 78].forEach(x => group.ellipse({ x, y: 34, width: 44, height: 26, fill: "#ff7a90", opacity: 0.55 }));

  const whites = [-52, 52].map(x => group.ellipse({ x, y: -24, width: 66, height: 80, fill: light, stroke: dark, strokeWidth: 5 }));
  const pupils = [-52, 52].map(x => group.ellipse({ x, y: -20, width: 30, height: 38, fill: dark }));
  const mouth = group.ellipse({ y: 62, width: 86, height: 10, fill: dark });

  // The mouth opens with the loudness of the voice, the eyes close for a moment, and the body breathes.
  s.voice(mouth, { height: [10, 66], width: [86, 68] });
  s.pulse([...whites, ...pupils], { height: 5 }, { every: [2.2, 5.5], seconds: 0.16, seed: options.seed ?? 1 });
  s.pulse(body, { height: 308 }, { every: 0, seconds: 3.4, seed: options.seed ?? 1 });

  const home = { x: options.x ?? 260, y: options.y ?? s.height - height / 2 - 120 };
  return {
    group,
    /** Moves the pupils: -1 is left or up, 1 is right or down, and 0 is the center. */
    look: (x = 0, y = 0, seconds = 0.25) => s.all(...pupils.map((pupil, i) => pupil.to({ x: (i ? 52 : -52) + x * 13, y: -20 + y * 12 }, seconds))),
    /** Lifts the right arm and moves it from side to side. */
    wave: () => s.sequence(right.to({ rotation: -150 }, 0.3, "easeOutBack"), right.to({ rotation: -110 }, 0.18), right.to({ rotation: -150 }, 0.18),
      right.to({ rotation: -110 }, 0.18), right.to({ rotation: -150 }, 0.18), right.to({ rotation: -18 }, 0.35)),
    /** Makes the avatar jump up and come down. */
    hop: (pixels = 70) => s.sequence(group.to({ y: home.y - pixels }, 0.22, "easeOutCubic"), group.to({ y: home.y }, 0.42, "easeOutBounce")),
    /** Lifts an arm to the side: "right" or "left". The arm stays there until rest(). */
    point: (side = "right") => (side === "left" ? left : right).to({ rotation: side === "left" ? 105 : -105 }, 0.35, "easeOutBack"),
    /** Puts the two arms down. */
    rest: () => s.all(left.to({ rotation: 18 }, 0.3), right.to({ rotation: -18 }, 0.3)),
  };
}
