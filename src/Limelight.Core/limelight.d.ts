// The script API of Limelight. A script calls presentation() one time, then scene() for each scene.
// Positions and sizes are in pixels. Times are in seconds. The position of a node is its center.

/** Sets the size, the frame rate and the background color of the presentation. Call it before the first scene. */
declare function presentation(options: {
  /** The width in pixels. It must be an even number. The default is 1920. */
  width?: number;
  /** The height in pixels. It must be an even number. The default is 1080. */
  height?: number;
  /** The frames for each second. The default is 30. */
  fps?: number;
  /** A hex color such as "#101820", or a list of two colors or more for a gradient. The default is black. */
  background?: string | string[];
  /** The direction of a gradient background in degrees. 0 goes from the left to the right. The default is 90, from the top to the bottom. */
  backgroundAngle?: number;
  /** The distance from the viewer to the frame in pixels, for nodes with a z, a rotationX or a rotationY. A small distance gives a strong perspective. The default is two times the height. */
  perspective?: number;
  /** The motion blur of the MP4. A node that moves fast then shows as a blur along its move, as a film camera gives, and the move looks smooth. true is the usual value. A number from 0 to 1 is the part of the time of one frame in which the shutter is open: 0.5 is the same as true, and 1 gives a long blur. A frame with a move takes about eight times as long to draw. The live player and the preview show no motion blur. */
  motionBlur?: boolean | number;
  /** The speech engine for say(). "auto" (the default) uses say on macOS, the speech of Windows, and the piper engine on Linux, where the speech program of the computer sounds like a machine. "piper" makes a natural voice on each platform with a Piper voice, which Limelight downloads on its first use: the voice option is then a name from the command "limelight voices", and its default is en_US-kristin-medium, whose recordings are in the public domain. Each voice has its own license, and some do not permit a commercial use: the command "limelight voices license <name>" shows it. "kokoro" makes the most natural voice with the Kokoro model, which Limelight downloads on its first use (350 MB): the voice option is then a name from the command "limelight voices kokoro", such as bm_fable, and its default is af_heart. "recorded" uses the voice of the author from the record command: a sentence with no recording has no speech. "none" makes no speech: say() then keeps the caption and takes its duration from the number of words. All other values are a command that makes an audio file: it has {out} at the place of the file path, and it gets the sentence in the environment variable LIMELIGHT_TEXT and on its standard input. */
  speech?: string;
  /** The name of the voice for say(): a voice of the computer, or with the piper engine a name from the command "limelight voices", or with the kokoro engine a name from the command "limelight voices kokoro". With the piper engine, a path such as "./my-voice" is a folder with a Piper voice that you made, relative to the script. */
  voice?: string;
  /** The languages of the presentation, such as ["en", "de"]. The command option --language selects one, and the first one is the default. The render command with --language all makes one MP4 for each language. */
  languages?: string[];
  /** The voice of each language, for the speech of that language: voices: { de: "de_DE-thorsten-medium" }. A language with no voice here has the voice of the voice option. */
  voices?: Record<string, string>;
  /** The folder with the recordings of the voice of the author, relative to the script. The default is "voice". The record command writes them, and the speech engine "recorded" uses them. */
  recordings?: string;
  /** The speech rate for say(), in words for each minute. */
  speechRate?: number;
  /** The fade in of each scene that does not set its own, in seconds. */
  fadeIn?: number;
  /** The fade out of each scene that does not set its own, in seconds. */
  fadeOut?: number;
  /** The variables of the state of a live presentation, with their start values: state: { score: 0 }. A key of a choice changes them, a goTo with a condition reads them, and a text shows the value of a variable at the place of its name in braces: s.text("Score: {score}"). The MP4 shows the start values. */
  state?: Record<string, number>;
  /** The time that the presenter plans for the full talk, in seconds. Each scene with no target gets an equal part of the time that the scenes with a target do not use. */
  talkTime?: number;
  /** The volume of each audio clip while a sentence of a say call sounds, as a part of its volume. The default is 0.35, thus music goes down under speech. Use 1 for no change. */
  duck?: number;
  /** The loudness of the MP4 in LUFS, such as -16 for a video on the web. With no value, the loudness does not change. */
  loudness?: number;
  /** The transition between scenes, for each scene that does not set its own. See the transition option of a scene. */
  transition?: Transition;
  /** The duration of a transition in seconds. The default is 0.6. */
  transitionTime?: number;
  /** The time in which a node with an id moves from the place of the node with the same id in the scene before. The default is 0.6. */
  moveTime?: number;
}): void;

/** An easing that a script defines with cubicBezier() or steps(). */
type EasingCurve = string & { curve?: true };

/** The easing of an animation: a name, or a curve from cubicBezier() or steps(). */
type Easing = EasingName | EasingCurve;

/** Makes an easing from a cubic Bezier curve, as the graph editor of a motion program and the transition of CSS give: box.to({ x: 900 }, 0.8, cubicBezier(0.2, 0.8, 0.2, 1)). The curve goes from (0, 0) to (1, 1), and the four numbers are its two control points. The first and the third number are from 0 to 1. The second and the fourth can be less than 0 or more than 1, thus the value goes past its end. */
declare function cubicBezier(x1: number, y1: number, x2: number, y2: number): EasingCurve;

/** Makes an easing that goes to its end in a number of equal steps, with no move between two steps: a clock hand, or a counter. */
declare function steps(count: number): EasingCurve;

/** dissolve: the two scenes change opacity. push: the new scene pushes the old scene out to the left. wipe: an edge moves from the left to the right. zoom: the old scene becomes larger and goes out. slideUp, slideDown and slideRight: the new scene pushes the old scene out to the top, to the bottom or to the right. iris: a circle opens from the center. blur: the two scenes go out of focus while one changes into the other. pixelate: the picture becomes large blocks and changes. glitch: rows of the picture jump to the side. fadeBlack: the old scene goes to black, then the new scene comes out of the black. A transition can also be the code of a shader, which reads the two scenes and the progress: "uniform shader from; uniform shader to; uniform float progress; uniform float2 iResolution; half4 main(float2 p) { return mix(from.eval(p), to.eval(p), progress); }". */
type Transition = "none" | "dissolve" | "push" | "wipe" | "zoom" | "slideUp" | "slideDown" | "slideRight" | "iris" | "blur" | "pixelate" | "glitch" | "fadeBlack" | (string & { shader?: true });

/** The language of this run of the script, such as "de": the language option of the command, or the first language of the presentation. An empty text if the presentation has no languages. */
declare const language: string;

/** Gives the text of the language of this run: s.say(tr({ en: "Hello.", de: "Hallo." })). If the object has no text in that language, the result is the text of the first language, and the review command tells about it. */
declare function tr(texts: Record<string, string>): string;

/** Makes the thumbnail of the presentation: one picture that stands for it. The body adds nodes as the body of a scene does, and the picture is the state at the end of the body. The thumbnail is not a scene and adds no time. The render command puts it into the MP4 as its cover and writes it as a PNG beside the MP4, the thumbnail command writes only the PNG, and the live presentation shows it until the presenter continues. A viewer sees a thumbnail at a small size: use five words or less, in a large size. */
declare function thumbnail(body: (s: Scene) => void, options?: ThumbnailOptions): void;
/** Tells that more scenes come after the last scene, for a presentation that grows while a person looks at it with the show command. The viewer then sees that the next scene is not ready, and not the end. Add scenes to the script while the show command runs: it runs the script again and keeps the place of the viewer. Remove the call when the last scene is in the script. */
declare function more(): void;
/** Makes a picture file the thumbnail. The path is relative to the script. The picture covers the frame. */
declare function thumbnail(path: string, options?: ThumbnailOptions): void;
/** Makes one frame of a scene the thumbnail. The time is in seconds from the start of the scene, and its default is 0. */
declare function thumbnail(frame: { scene: string; at?: number } & ThumbnailOptions): void;
interface ThumbnailOptions {
  /** The seconds for which the MP4 shows the thumbnail before the first scene. The default is 0: the MP4 starts with the first scene. The live presentation always shows the thumbnail first. */
  video?: number;
}

/** Adds a scene. Scenes follow each other in the sequence of the calls. A node shows only in its scene. */
declare function scene(name: string, body: (s: Scene) => void): void;
/** Adds a scene with options. */
declare function scene(name: string, options: SceneOptions, body: (s: Scene) => void): void;

interface SceneOptions {
  /** The time that the presenter plans to talk in the scene, in seconds. The presenter view shows the time in the scene against it, and how far the presenter is behind the plan. */
  target?: number;
  /** An effect over the full picture of the scene: its nodes and the background. The names and the shader code are those of the effect option of a node: scene("old film", { effect: "grain" }, s => { ... }). */
  effect?: string;
  /** The title of the scene for a person, such as "Why a script". The chapter marks of the MP4 and the handout show it. With no title, they show the name of the scene. */
  title?: string;
  /** The time in seconds in which the scene fades in from the background color. The nodes move in that time. */
  fadeIn?: number;
  /** The time in seconds in which the scene fades out to the background color. This time comes after the last call of the body, thus it makes the scene longer. */
  fadeOut?: number;
  /** The transition from this scene to the scene that follows. It shows the last frame of this scene together with the start of that scene, for the transition time. A scene with a transition has no fade out, and the scene that follows has no fade in. */
  transition?: Transition;
  /** The duration of the transition in seconds. The default is 0.6. */
  transitionTime?: number;
  /** The time in which a node with an id moves from the place of the node with the same id in the scene before. The default is 0.6. */
  moveTime?: number;
}

/** The names of the easing functions. easeInBack goes back before it moves, and easeOutBack goes past its end and comes back. spring and easeOutElastic swing around the end value. easeOutBounce bounces as a ball on a floor. */
type EasingName = "linear" | "easeInQuad" | "easeOutQuad" | "easeInOutQuad" | "easeInCubic" | "easeOutCubic" | "easeInOutCubic" | "easeInBack" | "easeOutBack" | "spring" | "easeOutElastic" | "easeOutBounce";

/** The properties of a node that can change with time. */
interface Animated {
  x?: number;
  y?: number;
  /** From 0 (not visible) to 1. */
  opacity?: number;
  /** 1 is the size of the node. */
  scale?: number;
  /** In degrees, clockwise. */
  rotation?: number;
  /** The depth in pixels. A positive value is nearer to the viewer, thus the node is larger. */
  z?: number;
  /** The place of the node in the draw sequence. The default is 0. A node with a larger layer draws above a node with a smaller layer, and nodes with the same layer keep the sequence of the script. A layer applies between the nodes of one scene or of one group. An animation of the layer brings a node to the front or to the back. */
  layer?: number;
  /** The rotation around the horizontal axis, in degrees. */
  rotationX?: number;
  /** The rotation around the vertical axis, in degrees. */
  rotationY?: number;
  /** The width in pixels of a rectangle, an ellipse, an image or a video. An animation of the width makes the node grow from its center. To make a bar grow from one end, use a line with a large thickness and an animation of its progress. An animation does not change the wrap width of a text node. */
  width?: number;
  /** The height in pixels of a rectangle, an ellipse, an image or a video. */
  height?: number;
  /** The part of a line node that shows, from 0 (nothing) to 1 (the full line). An animation from 0 to 1 makes the line grow from its start. */
  progress?: number;
  /** The blur of the node in pixels. An animation from 20 to 0 brings a node into focus. */
  blur?: number;
  /** For a sprite: the place of the picture that shows, from zero. */
  frame?: number;
  /** For a node with an effect: the strength of the effect, from 0 (no effect) to 1. */
  effect?: number;
  /** For a group with a clip: the center of the shape that cuts its nodes, as a distance from the position of the group. */
  clipX?: number;
  clipY?: number;
  /** For a group with a clip: the size of the shape that cuts its nodes. An animation from 0 to the full width shows the content from its center. */
  clipWidth?: number;
  clipHeight?: number;
  /** The part of the characters of a text node that shows, from 0 (nothing) to 1 (the full text). An animation from 0 to 1 with the linear easing types the text on the screen. */
  reveal?: number;
}

/** The properties that an animation can change: the numbers of Animated, and the fill color. */
interface AnimationTarget extends Animated {
  /** A hex color. The color changes in steps from the current color to this color. */
  fill?: string;
  /** A hex color for the outline of a node that has a stroke. */
  stroke?: string;
}

/** The options that each node accepts. */
interface NodeOptions extends Animated {
  /** A name that the node shares with a node of the scene before this scene. At the start of the scene, the node moves from the position, the size and the color of that other node to its own. Use it for a title that stays while its scene changes. The script must make the node at the start of the scene, and the scene must have no fade in. */
  id?: string;
  /** "live" shows the node only in the live presentation, for example the text that names the key of a choice. "video" shows it only in the linear MP4. With no value, the node shows in the two. */
  only?: "live" | "video";
  /** True for a node that keeps its place in the frame while the camera of the scene moves, for example a heading. A node in a group follows its group. */
  fixed?: boolean;
  /** A condition on the state of a live presentation. The node shows only if each test passes: s.text("Well done!", { when: { score: { atLeast: 3 } } }). A number is a test for that value. A group with a condition shows or hides all its nodes. The MP4 has the start values of the state. */
  when?: Record<string, number | { is?: number; not?: number; atLeast?: number; atMost?: number; moreThan?: number; lessThan?: number }>;
  /** An effect that a shader draws from the picture of the node, or of the nodes of a group. "glow" adds light around the bright parts, "gray" removes the color, "chromatic" moves the red part and the blue part away from each other, "glitch" makes rows jump to the side, and "grain" adds the grain of film. The effect can also be the code of a shader, which reads the picture: "uniform shader content; uniform float2 iResolution; uniform float iTime; uniform float iValue; half4 main(float2 p) { return content.eval(p).bgra; }". The strength is the effect property, which an animation changes: node.to({ effect: 0 }, 1). */
  effect?: "none" | "glow" | "gray" | "chromatic" | "glitch" | "grain" | (string & { shader?: true });
  /** The strength of the effect at the start, from 0 (no effect) to 1. The default is 1. */
  effectValue?: number;
  /** The way the colors of the node mix with the picture below it. "add" and "screen" make the picture brighter, for light and glow. "multiply" makes it darker. The default is "normal": the node covers the picture. */
  blend?: "normal" | "add" | "screen" | "multiply" | "overlay" | "lighten" | "darken";
  /** A shadow below the node. Each value has a default: { x: 0, y: 12, blur: 30, color: "#000000", opacity: 0.5 }. The shadow follows the shape of the content: for a picture with a clear background, an SVG image, a Lottie animation and an embedded scene with no background, only the parts that are not clear have a shadow. A group has no shadow. */
  shadow?: { x?: number; y?: number; blur?: number; color?: string; opacity?: number };
}

/** The options for a fill that is a gradient. A rectangle, an ellipse, a text and a line accept them. */
interface GradientOptions {
  /** Two hex colors or more. The fill goes from the first color to the last one. It replaces the fill color. */
  gradient?: string[];
  /** The direction in degrees. 0 goes from the left to the right. The default is 90, from the top to the bottom. */
  gradientAngle?: number;
  /** True for a gradient from the center of the node to its edge. */
  radial?: boolean;
}

/** The point of a node that is at its x and y. */
type Anchor = "center" | "left" | "right" | "top" | "bottom" | "top-left" | "top-right" | "bottom-left" | "bottom-right";

/** The options for the outline, the corners and the anchor of a rectangle, an ellipse, an image and a video. */
interface BoxOptions extends NodeOptions {
  /** The radius of the corners in pixels. An ellipse ignores it. */
  radius?: number;
  /** The hex color of the outline. With no stroke, the node has no outline. */
  stroke?: string;
  /** The width of the outline in pixels. The default is 4. */
  strokeWidth?: number;
  /** The point of the node that is at x and y. The default is "center". With "left", an animation of the width makes the node grow to the right. The scale and the rotation also use this point. */
  anchor?: Anchor;
}

interface ShapeOptions extends BoxOptions, GradientOptions {
  /** A hex color such as "#ff8800". The default is white. "none" gives no fill, for a node that has only an outline. */
  fill?: string;
  /** The blur in pixels of the picture below a rectangle, for a panel of frosted glass. Give the rectangle a fill with a low opacity. */
  backdropBlur?: number;
}

/** A line from (x1, y1) to (x2, y2), or through a list of points. The x and the y of an animation move its start, and the full line moves with it. */
interface LineOptions extends NodeOptions, GradientOptions {
  x1?: number;
  y1?: number;
  x2?: number;
  y2?: number;
  /** Three points or more, each as [x, y], for a line with corners. It replaces x1, y1, x2 and y2. The progress follows the full length, and the arrow head points along the last part. */
  points?: [number, number][];
  /** A hex color. The default is white. */
  fill?: string;
  /** The thickness in pixels. The default is 4. The ends of a line are round. A line with an arrow has a flat start. */
  thickness?: number;
  /** True for an arrow head at the end of the line. */
  arrow?: boolean;
}

interface TextOptions extends NodeOptions, GradientOptions {
  /** The font size in pixels. The default is 48. */
  size?: number;
  /** A hex color. The default is white. */
  fill?: string;
  /** True for the bold weight. */
  bold?: boolean;
  /** The path of a font file, relative to the script. With no font, text uses the Inter typeface. */
  font?: string;
  /** True for the monospace typeface, for code. Each character has the same width. */
  mono?: boolean;
  /** The side of the text that is at x. With "left", x is the left edge of each line. With "right", x is the right edge. The default is "center". The text is always centered on y. */
  align?: "left" | "center" | "right";
  /** The width in pixels where a line goes on to a new line at a space. With no width, only a line break (\n) in the text starts a new line. */
  width?: number;
  /** The distance between lines, as a multiple of the size. The default is 1.25. */
  lineHeight?: number;
  /** False for a text that shows its marks as they are. A text reads these marks: **bold** for the bold weight, `code` for the code typeface, and [words](#b7f04a) for a color. A backslash before a mark makes it a normal character. A text in the code typeface and a text with spans do not read the marks. */
  rich?: boolean;
  /** Parts of the text with their own color or weight. The start and the end are positions in the text, and the end is not a part of the span. A text with spans cannot have a width. */
  spans?: { start: number; end: number; fill?: string; bold?: boolean }[];
}

/** The options of a code node. It is a text node in the monospace typeface, aligned to the left, with a line height of 1.5. */
interface CodeOptions extends TextOptions {
  /** The language for the syntax colors: "js", "ts", "csharp", "python" or "json". The default is "js". */
  language?: "js" | "ts" | "javascript" | "typescript" | "csharp" | "cs" | "python" | "py" | "json";
  /** Colors that replace the default colors of the token kinds. */
  theme?: { keyword?: string; string?: string; number?: string; comment?: string; function?: string; type?: string };
}

/** With no size, the node has the size of the file. With only a width or only a height, the other side keeps the shape. */
interface ImageOptions extends BoxOptions {
}

interface VideoOptions extends ImageOptions {
  /** The start of the source part, in seconds of the file. The default is 0. */
  start?: number;
  /** The end of the source part, in seconds of the file. The default is the end of the file. */
  end?: number;
  /** True to start the source part again at its end. If false, the last frame stays. */
  loop?: boolean;
  /** True to continue to play while the playback waits at a mark. Use it with loop. */
  ambient?: boolean;
  /** True to play the audio of the video also. That audio stops at the end of the scene. */
  audio?: boolean;
  /** The volume of the audio, where 1 is the volume of the file. */
  volume?: number;
}

/** The options of a Lottie animation: the size options of an image, and the time options of a video. */
interface LottieOptions extends ImageOptions {
  /** The start of the part of the animation that plays, in seconds of the file. The default is 0. */
  start?: number;
  /** The end of that part, in seconds of the file. The default is the end of the animation. */
  end?: number;
  /** True to start the part again at its end. If false, the last frame stays. */
  loop?: boolean;
  /** True to continue to play while the playback waits at a mark. Use it with loop. */
  ambient?: boolean;
}

/** The options of particles: many small parts that leave the position of the node. The kind gives a value to each option, and an option of the script replaces that value. */
interface ParticleOptions extends NodeOptions {
  /** "confetti" (the default): pieces of paper fly up from one place, turn, and fall. "sparks": bright points leave one place in each direction. "snow": flakes fall slowly from the top of the frame, in a loop. */
  kind?: "confetti" | "sparks" | "snow";
  /** The number of parts, from 1 to 5000. */
  count?: number;
  /** The hex colors of the parts. Each part gets one of them. */
  colors?: string[];
  /** The shape of a part. A line points in the direction of its move. */
  shape?: "rect" | "circle" | "line";
  /** The smallest and the largest speed of a part at its start, in pixels for each second. */
  speedMin?: number;
  speedMax?: number;
  /** The direction of the parts in degrees: 0 is to the right, -90 is up, and 90 is down. */
  angle?: number;
  /** The angle around the direction in which the parts leave, in degrees. 360 is each direction. */
  spread?: number;
  /** The acceleration down, in pixels for each second in each second. */
  gravity?: number;
  /** The time that a part shows, in seconds. A part goes out at the end of that time. */
  life?: number;
  /** The smallest and the largest size of a part, in pixels. */
  sizeMin?: number;
  sizeMax?: number;
  /** The time in which the parts start, in seconds. 0 starts all the parts at the cursor. */
  emit?: number;
  /** The distance that a part moves from side to side, in pixels. */
  sway?: number;
  /** The turn of a part, in degrees for each second. */
  spin?: number;
  /** A number that selects the places and the speeds. Two nodes with the same seed have the same parts. */
  seed?: number;
  /** The width and the height of the area in which the parts start. The default is one place. */
  width?: number;
  height?: number;
  /** True for parts that start again at the end of their life, thus the node shows parts for all its time. */
  loop?: boolean;
}

/** The options of an embed node: the size options of an image, the time options of a video, and a background. */
interface EmbedOptions extends VideoOptions {
  /** The hex color behind the nodes of the embedded scene. With no background, the scene is clear where no node draws. */
  background?: string;
}

interface AudioOptions {
  /** 1 is the volume of the file. */
  volume?: number;
  fadeIn?: number;
  fadeOut?: number;
  /** The start of the source part, in seconds of the file. */
  start?: number;
  /** The end of the source part, in seconds of the file. */
  end?: number;
  /** True to start the source part again at its end. With no duration, the clip then plays to the end of the presentation. */
  loop?: boolean;
  /** The time that the clip sounds for. */
  duration?: number;
  /** The volume of the clip while a sentence of a say call sounds, as a part of its volume. The default is the duck value of the presentation, 0.35. Use 1 for a clip that must not become quieter. */
  duck?: number;
}

/** An animation that play() or stagger() starts. */
interface Animation {
  /** Makes the same animation with a wait before its start. */
  delay(seconds: number): Animation;
}

interface SceneNode {
  /** Makes an animation that changes the properties to new values. The default easing is easeInOutCubic. */
  to(properties: AnimationTarget, seconds?: number, easing?: Easing): Animation;
  /** Makes an animation that starts at the given values and ends at the values that the node has now: s.play(box.from({ y: 1200, opacity: 0 }, 0.6)). The node shows the given values from the start of its scene, thus the script makes the node at its end place and needs no opacity of 0. The default duration is 0.5 seconds, and the default easing is easeOutCubic. */
  from(properties: Animated, seconds?: number, easing?: Easing): Animation;
  /** Makes an animation that moves the node along a smooth curve: from its position through each point, in the sequence of the list. The node has the same speed on all of the curve, and the easing changes that speed. The default duration is 1 second. */
  along(points: { x: number; y: number }[], seconds?: number, easing?: Easing): Animation;
  /** The place of the node in the frame at a time: the x and the y of its position, its rotation in degrees and its scale, with its groups, the camera of its scene and each animation that the script made until now. In a bake, the script knows each animation of the scene. */
  at(time: number): { x: number; y: number; rotation: number; scale: number };
  /** Changes a point of the frame into a point of the space of this node at a time: the space in which the nodes of a group have their positions. */
  toLocal(x: number, y: number, time: number): { x: number; y: number };
  /** Writes values of properties at a time: node.set({ rotation: 30 }, time). A bake writes a value for each frame, and the value changes in a straight line between two frames. After a longer time with no write, the value stays and then changes at the time of the write, thus one write is a step. */
  set(properties: Animated, time: number): void;
  /** The box of the node in the space of its parent, for the position that the node has when the script calls this. A rectangle with the same parent that gets this object covers the node. */
  box(): Box;
  /** The box of the node in the space of the scene. Use it to connect two nodes of different groups with a line. It does not follow a scale or a rotation of a group. */
  sceneBox(): Box;
}

/** The center and the size of a box. A rectangle that gets this object covers the box: s.rect({ ...text.lineBox(2), fill: "#335533" }). */
interface Box {
  x: number;
  y: number;
  width: number;
  height: number;
}

/** Code that changes from one version to the next. It is a group, thus an animation can move it or change its opacity. */
interface CodeChange extends SceneNode {
  /** Makes the animation from the current version to the next version. A line that is in the two versions moves to its new place. The other lines of the current version fade out, and the new lines fade in with a mark behind them. */
  next(seconds?: number): Animation;
}

/** The options of the in and the out animation of the parts of a text. */
interface PartsOptions {
  /** The time between the starts of two parts, in seconds. The default is 0.04. */
  each?: number;
  /** The duration of the animation of one part, in seconds. The default is 0.5. */
  seconds?: number;
  easing?: Easing;
  /** The sequence of the starts: from the first part ("start", the default), from the last part ("end"), from the center, from the two edges, or with no pattern ("random"). */
  order?: "start" | "end" | "center" | "edges" | "random";
}

/** A text that split() divided into parts. It is a group, thus an animation moves and turns all the parts as one. */
interface TextParts extends SceneNode {
  /** The parts, in the sequence of the text. Each part is a text node with its own animations. */
  parts: TextNode[];
  /** Makes an animation that brings each part in, one after the other: s.play(title.in({ y: 60, opacity: 0 }, { each: 0.05, easing: "spring" })). Each part starts at the given values and ends at its own values. The x and the y are distances from the place of the part. With no values, the parts fade in. */
  in(from?: Animated, options?: PartsOptions): Animation;
  /** Makes an animation that sends each part out, one after the other. Each part ends at the given values. The x and the y are distances from the place of the part. With no values, the parts fade out. */
  out(to?: Animated, options?: PartsOptions): Animation;
}

/** The options of split(): the options of a text, and the kind of the parts. A text of parts has no spans. */
interface SplitOptions extends TextOptions {
  /** One part for each letter (the default), each word or each line. */
  by?: "letter" | "word" | "line";
}

/** A text node. */
interface TextNode extends SceneNode {
  /** The box of one line of the text. The first line is 0. The box is for the position of the node when the script made it. */
  lineBox(index: number): Box;
  /** The value of the reveal property that shows the given number of lines: text.to({ reveal: text.revealFor(2) }, 1). */
  revealFor(lines: number): number;
}

/** The options of a row, a column and a grid. The x and the y are the position of the container, and the anchor says which point of the container is there. */
interface ContainerOptions extends NodeOptions {
  /** The space between two nodes in pixels. */
  gap?: number;
  /** The space between the edge of the container and its nodes in pixels. */
  padding?: number;
  /** The place of each node across the direction of the container: "start" is the top of a row and the left of a column. The default is "center". */
  align?: "start" | "center" | "end";
  /** A fixed width in pixels. With no width, the container is as wide as its nodes. */
  width?: number;
  /** A fixed height in pixels. */
  height?: number;
  /** Where the nodes go if a fixed size leaves space along the direction of the container. "between" puts the same space between each two nodes. The default is "start". */
  justify?: "start" | "center" | "end" | "between";
  /** The number of columns of a grid. The default is 2. */
  columns?: number;
  /** A rectangle behind the nodes that gets the size of the container: background: { fill: "#1a2333", radius: 20 }. */
  background?: ShapeOptions;
  /** The point of the container that is at x and y. The default is "center". */
  anchor?: Anchor;
}

/** One step of a terminal session. A text that starts with "$ " is a command that the terminal types. Each other text is output. */
type TerminalStep = string | { type: string; prompt?: string } | { print: string; color?: string } | { wait: number } | { clear: true };

interface TerminalOptions extends NodeOptions {
  /** The number of characters in one line. The default is 80. A longer line continues on the next line. */
  columns?: number;
  /** The number of lines. The default is 14. A full terminal moves its lines up. */
  rows?: number;
  /** The size of the text in pixels. The default is 28. The size of the terminal comes from the columns, the rows and this size. */
  size?: number;
  /** A title in the top bar of the terminal. */
  title?: string;
  /** The text before a command that a step types. The default is "$ ". */
  prompt?: string;
  /** The number of characters that a step types in one second. The default is 18. */
  typeSpeed?: number;
  /** For a file from asciinema: how many times faster than the record the session plays. */
  speed?: number;
  /** For a file from asciinema: the longest time with no output in seconds. A longer time becomes this time. The default is 2. */
  maxIdle?: number;
  /** The color of the panel, and the color of the text. */
  fill?: string;
  color?: string;
}

/** The shape that cuts the nodes of a group. */
interface ClipOptions {
  /** The center of the shape, as a distance from the position of the group. The default is 0. */
  x?: number;
  y?: number;
  width: number;
  height: number;
  /** The radius of the corners of the rectangle. */
  radius?: number;
  /** True for an ellipse. */
  ellipse?: boolean;
}

/** The options of a group. */
interface GroupOptions extends NodeOptions {
  /** A shape that cuts the nodes of the group: only the parts of the nodes inside the shape show. The shape moves and turns with the group. An animation changes it: s.play(group.to({ clipWidth: 800 }, 0.6)) makes the shape wider, thus the content comes out from behind an edge. The properties are clipX, clipY, clipWidth and clipHeight. */
  clip?: ClipOptions;
}

/** A group draws nothing. The position and the rotation of its nodes are relative to the group. If one of its nodes has a z, a rotationX or a rotationY, the group draws its nodes from the farthest to the nearest, thus six nodes can make a cube. If not, the nodes keep the sequence of the script. */
interface Group extends SceneNode {
  text(text: string, options?: TextOptions): TextNode;
  /** Adds a text as parts in this group. See the split function of a scene. */
  split(text: string, options?: SplitOptions): TextParts;
  /** Adds code with syntax colors. The fill is the color of the names and the punctuation. */
  code(code: string, options?: CodeOptions): TextNode;
  /** Adds code that changes: codeChange([before, after]). The x is the left edge of the code, and the first version is centered on the y. The mark is the color behind each new line, and "none" gives no mark. */
  codeChange(versions: string[], options?: CodeOptions & { mark?: string }): CodeChange;
  rect(options?: ShapeOptions): SceneNode;
  ellipse(options?: ShapeOptions): SceneNode;
  /** Adds a formula in the LaTeX language: s.formula("x = \\frac{-b \\pm \\sqrt{b^2 - 4ac}}{2a}", { size: 80 }). In a JavaScript text, write each backslash two times, or use String.raw. The size is the size of the text of the formula in pixels, with a default of 64, and the fill is its color. The formula is an image node, thus it has the options and the animations of an image. */
  formula(tex: string, options?: ImageOptions & { size?: number; fill?: string; inline?: boolean }): SceneNode;
  /** Adds a rectangle that a shader draws. A shader is a small program in the shader language of Skia (SkSL) that gives the color of each pixel: half4 main(float2 position). It can read "uniform float2 iResolution" (the size of the rectangle), "uniform float iTime" (the seconds since the node started, which continue while the playback waits at a mark) and "uniform float iValue" (a number that an animation changes: node.to({ value: 1 }, 2)). With no size, the rectangle is the full frame. */
  shader(code: string, options?: BoxOptions): SceneNode;
  /** Adds a sprite in this group. See the sprite function of a scene. */
  sprite(paths: string[], options?: ImageOptions & { frame?: number }): Group;
  /** Adds an embedded scene in this group. See the embed function of a scene. */
  embed(body: (inner: Scene) => void, options?: EmbedOptions): SceneNode;
  /** Adds particles in this group. See the particles function of a scene. */
  particles(options?: ParticleOptions): SceneNode;
  /** Adds an animation from a Lottie file in this group. See the lottie function of a scene. */
  lottie(path: string, options?: LottieOptions): SceneNode;
  /** Adds a terminal in this group, with its center at the center of the group. See the terminal function of a scene. */
  terminal(session: TerminalStep[] | string, options?: TerminalOptions): Group;
  line(options?: LineOptions): SceneNode;
  image(path: string, options?: ImageOptions): SceneNode;
  video(path: string, options?: VideoOptions): SceneNode;
  group(options?: GroupOptions): Group;
  /** Adds a row in this group. */
  row(options: ContainerOptions, body: (row: Group) => void): Group;
  /** Adds a column in this group. */
  column(options: ContainerOptions, body: (column: Group) => void): Group;
  /** Adds a grid in this group. */
  grid(options: ContainerOptions, body: (grid: Group) => void): Group;
}

/** The camera of a scene. With no animation, it looks at the center of the frame with a zoom of 1. */
interface Camera {
  /** Makes an animation of the camera. The x and the y are the point of the scene that goes to the center of the frame. A zoom of 2 shows the scene at two times its size around that point. The rotation is in degrees, clockwise. */
  to(properties: { x?: number; y?: number; zoom?: number; rotation?: number }, seconds?: number, easing?: Easing): Animation;
}

/** The object that the body of a scene gets. Each call adds to the timeline at the cursor. */
interface Scene {
  /** The camera of the scene: s.play(s.camera.to({ x: 400, y: 300, zoom: 2 }, 1)). A node with fixed: true does not follow it. */
  camera: Camera;
  text(text: string, options?: TextOptions): TextNode;
  /** Adds a text as a group of parts: one text node for each letter, each word or each line. The picture is the picture of text() with the same options. Each part has its own animation, thus the letters of a title come in one after the other: const title = s.split("Limelight", { x: 960, y: 400, size: 200, bold: true }); s.play(title.in({ y: 80, opacity: 0, scale: 0.5 }, { each: 0.05, easing: "spring" })). */
  split(text: string, options?: SplitOptions): TextParts;
  /** Adds code with syntax colors. The fill is the color of the names and the punctuation. */
  code(code: string, options?: CodeOptions): TextNode;
  /** Adds code that changes: codeChange([before, after]). The x is the left edge of the code, and the first version is centered on the y. The mark is the color behind each new line, and "none" gives no mark. */
  codeChange(versions: string[], options?: CodeOptions & { mark?: string }): CodeChange;
  rect(options?: ShapeOptions): SceneNode;
  ellipse(options?: ShapeOptions): SceneNode;
  /** Adds a terminal that plays a session, and moves the cursor to the end of the session. The session is a list of steps: "$ ls" or { type: "ls" } types a command, a text or { print: "done", color: "#3fb950" } prints lines, { wait: 1 } waits, and { clear: true } makes the terminal empty. The session can also be the path of a file that the asciinema program recorded. The terminal is text, thus it is sharp at each size. */
  terminal(session: TerminalStep[] | string, options?: TerminalOptions): Group;
  /** Adds a formula in the LaTeX language: s.formula("x = \\frac{-b \\pm \\sqrt{b^2 - 4ac}}{2a}", { size: 80 }). In a JavaScript text, write each backslash two times, or use String.raw. The size is the size of the text of the formula in pixels, with a default of 64, and the fill is its color. The formula is an image node, thus it has the options and the animations of an image. */
  formula(tex: string, options?: ImageOptions & { size?: number; fill?: string; inline?: boolean }): SceneNode;
  /** Adds a rectangle that a shader draws. A shader is a small program in the shader language of Skia (SkSL) that gives the color of each pixel: half4 main(float2 position). It can read "uniform float2 iResolution" (the size of the rectangle), "uniform float iTime" (the seconds since the node started, which continue while the playback waits at a mark) and "uniform float iValue" (a number that an animation changes: node.to({ value: 1 }, 2)). With no size, the rectangle is the full frame. */
  shader(code: string, options?: BoxOptions): SceneNode;
  /** Adds a line. With arrow: true, the line has an arrow head at its end. */
  line(options?: LineOptions): SceneNode;
  /** Adds a group of nodes that move and turn as one. */
  group(options?: GroupOptions): Group;
  /** Adds a row: a group that puts its nodes side by side. The body adds the nodes, and a node needs no x and no y. When the body ends, each node gets its position. An animation cannot change the x or the y of a node in a container. */
  row(options: ContainerOptions, body: (row: Group) => void): Group;
  /** Adds a column: a group that puts its nodes one below the other. */
  column(options: ContainerOptions, body: (column: Group) => void): Group;
  /** Adds a grid: a group that puts its nodes in rows with a given number of columns. Each column is as wide as its widest node. */
  grid(options: ContainerOptions, body: (grid: Group) => void): Group;
  /** The width of the frame in pixels. */
  width: number;
  /** The height of the frame in pixels. */
  height: number;
  /** The path is relative to the script. */
  image(path: string, options?: ImageOptions): SceneNode;
  /** Adds a scene that plays in a rectangle of this scene, as a video does: a picture in a picture, and a part that a script uses again. The body adds the nodes of the embedded scene, which has the size of the frame and its own time from zero: s.embed(inner => { inner.text("Hello", { x: 960, y: 540 }); inner.wait(2); }, { x: 1400, y: 300, width: 640, radius: 20 }). The node starts at the cursor and does not move it. It has the options of a video: start, end, loop and ambient. With no size, the node has the size of the frame. A wait for an input and an audio clip in the body have no effect. */
  embed(body: (inner: Scene) => void, options?: EmbedOptions): SceneNode;
  /** Adds particles at the cursor: many small parts that leave the position of the node. s.particles({ x: 960, y: 700 }) is confetti that flies up from that place. The place of each part is a function of the time, thus each render gives the same picture. The parts continue to move while the live presentation waits. */
  particles(options?: ParticleOptions): SceneNode;
  /** Adds an animation from a Lottie file, which After Effects and other programs export as JSON. The animation starts at the cursor. With no size, the node has the size of the animation. It draws as shapes, thus it is sharp at each size. The path is relative to the script. */
  lottie(path: string, options?: LottieOptions): SceneNode;
  /** Adds a video that starts its playback at the cursor. The path is relative to the script. */
  video(path: string, options?: VideoOptions): SceneNode;
  /** Adds an audio clip at the cursor, from an audio file or a video file. It does not move the cursor, and it can continue into the subsequent scenes. */
  audio(path: string, options?: AudioOptions): void;
  /** Starts all the animations at the cursor, then moves the cursor to the end of the longest one. */
  play(...animations: Animation[]): void;
  /** Starts the animations one after the other, with the given time between two starts. Then it moves the cursor to the end of the animation that ends last. A list of animations is one step: its animations start together. */
  stagger(seconds: number, ...animations: (Animation | Animation[])[]): void;
  /** Makes one animation that runs the given animations together. It does not start them: give the result to play() or stagger(). */
  all(...animations: Animation[]): Animation;
  /** Makes one animation that runs the given animations one after the other. It does not start them: give the result to play() or stagger(). */
  sequence(...animations: Animation[]): Animation;
  /** The time of the cursor, in seconds of the presentation. */
  now: number;
  /** Runs a function for each frame from the cursor to the end of the scene, when the scene ends: s.bake((time, step) => eye.set({ x: target.at(time).x }, time)). At that moment each animation of the scene is known, thus the function can read the place of each node at the time. In the function, the cursor is at the time of the frame, thus an animation that it plays starts there. Use it for a thing that follows a different thing, and for the clock of a character. With the waits option, the function also runs for a loop of that number of seconds at each wait of the scene, with waiting as true: the live player shows the loop while it waits at the mark. In a loop, the time is a time after the end of each presentation, and the values that the function writes go back to their start values at the end of the loop. */
  bake(tick: (time: number, step: number, waiting: boolean) => void, options?: { waits?: number }): void;
  /** Runs a body with the cursor at a time, then puts the cursor back: s.at(12.5, () => s.play(box.to({ x: 900 }, 1))). */
  at(time: number, body: () => void): void;
  /** The loudness of the speech at a time, from 0 (no sentence sounds) to 1. */
  loudness(time: number): number;
  /** The shape of the mouth for the speech at a time: how far it is open, and how round it is, each from 0 to 1. The mouth is round for an o and a u, closed for an m, a b and a p, and wide for an e and an i. The shape is an estimate from the letters of each word and the loudness, because the speech program does not give the time of each sound. */
  mouth(time: number): { open: number; round: number };
  /** The sentences that the say calls of the scene made until now, each with its text, its start, its end and the start of each word. In a bake, the list has each sentence of the scene. */
  spoken(): { text: string; start: number; end: number; words: { text: string; start: number }[] }[];
  /** Makes properties of a node follow the voice. Each property has a list of two values: the value while no sentence sounds, and the value for a loud sound. s.voice(mouth, { height: [8, 60] }) opens a mouth with the loudness of each sentence that a say() call of the scene makes after this call. With no speech, the mouth opens for each word. */
  voice(node: SceneNode, ranges: Record<string, [number, number]>): void;
  /** Makes a node, or a list of nodes, do a short change and come back, again and again to the end of the scene: s.pulse([leftEye, rightEye], { height: 4 }, { every: [2, 6] }) is a blink. The "every" option is the time between two changes in seconds, or a list of the shortest and the longest time. The times look random, but they are a function of the seed. The "seconds" option is the duration of one change, with a default of 0.16. The pulses stop while the live presentation waits at a mark. */
  pulse(nodes: SceneNode | SceneNode[], properties: Animated, options?: { every?: number | [number, number]; seconds?: number; easing?: Easing; seed?: number }): void;
  /** Adds a sprite: a group of pictures that shows one of them. The frame property is the place of that picture in the list, from zero: s.play(mouth.to({ frame: 2 }, 0)). The pictures have the size options of an image. */
  sprite(paths: string[], options?: ImageOptions & { frame?: number }): Group;
  /** Runs the body, then puts the cursor back to the time before the body. The things of the body thus run while the script continues: s.background(() => s.play(group.to({ rotationY: 360 }, 6))); s.terminal(steps); turns the group while the terminal types. Use it also for a sentence that sounds during a long animation. A scene does not end before the end of the body. A body cannot have a wait for an input, a choice, a jump or a change of the state. */
  background(body: () => void): void;
  /** Moves the cursor. */
  wait(seconds: number): void;
  /** Sets a hold mark: the playback stops here until the presenter gives an input. Audio and ambient videos continue. */
  waitForInput(): void;
  /** Asks the viewer a question and sets a hold mark. Use it in a presentation for the show command, which gives the answer to the program that reads its output, such as an LLM. Give one kind of answer: options (2 to 8 texts; with many: true the viewer can select more than one), scale (the largest number of a scale from 1, such as 5), text: true for a short text, or html for a form of your own. The html is the controls of the form, such as <label>Days <input name="days" type="number" min="1" max="30" required></label>. The answer is an object with the value of each control that has a name: a number for a number field and a range, true or false for one check box, a list for check boxes with the same name and for a select with multiple, and a text for each other control. A required control stops the send until it has a value. A script and an event attribute in the html have no effect. The name is the name of the answer. The prompt is the text above the controls; show the question in the scene also. The window player and the MP4 have no answer: the mark is a wait for an input there. */
  ask(name: string, options: { prompt?: string; options?: string[]; many?: boolean; scale?: number; text?: boolean; html?: string }): void;
  /** Says a sentence: it makes the speech, shows the sentence as a caption while it sounds, and moves the cursor to the end of the speech plus a pause. The body runs at the start of the sentence, thus its animations run while the sentence sounds. */
  say(text: string, body?: () => void): void;
  /** Says a sentence with options. The pause is the silence after the sentence in seconds, with a default of 0.3. A cue in the sentence starts a function when the voice says a word: s.say("First the {box} comes in.", { box: () => s.play(box.to({ opacity: 1 }, 0.4)) }). The cue {name|some words} has a name that is not its word. The time of a word is an estimate from the sound, with an error of about 0.1 seconds. */
  say(text: string, options: { pause?: number; volume?: number; voice?: string; [cue: string]: unknown }, body?: () => void): void;
  /** Starts a caption at the cursor. It does not move the cursor. With no duration, the caption shows until the subsequent caption or the end of the scene. An empty text stops the current caption. A caption that is wider than 90 % of the frame goes on to a new line, and a line break (\n) also starts a new line. The MP4 holds the captions as a subtitle stream. */
  caption(text: string, seconds?: number): void;
  /** Starts a note for the presenter at the cursor. It does not move the cursor. The note shows only in the presenter view of the live player, until the subsequent note or the end of the scene. An empty text stops the current note. */
  note(text: string): void;
  /** Sets a choice mark: the playback stops here until the presenter presses one of the keys, then it goes to the scene of that key. A key is one letter or one digit. For example { 1: "details", 2: "summary" }. Audio and ambient videos continue. */
  choice(keys: Record<string, string | { scene: string; set?: Record<string, number>; add?: Record<string, number> }>): void;
  /** Sets a jump mark: the playback goes from here to the start of the scene. Put it at the end of a scene. A scene with no goTo continues with the scene that follows. */
  goTo(scene: string): void;
  /** Sets a jump mark with a condition: the playback goes to the scene only if each test of the state passes, for example s.goTo("win", { if: { score: { atLeast: 3 } } }). A number is a test for that value. If a test does not pass, the playback continues after the mark. The MP4 has no state, thus it does not jump. */
  goTo(scene: string, options: { if: Record<string, number | { is?: number; not?: number; atLeast?: number; atMost?: number; moreThan?: number; lessThan?: number }> }): void;
  /** Sets a state mark: when the live playback passes it, the variables get these values. The presentation must have the variables: presentation({ state: { score: 0 } }). */
  setState(values: Record<string, number>): void;
  /** Sets a state mark: when the live playback passes it, it adds these numbers to the variables. */
  addState(values: Record<string, number>): void;
  /** Records the body as a loop that the playback does again until the presenter gives an input. Make the end of the body equal to its start. */
  loopUntilInput(body: () => void): void;
}

/** The library of parts of Limelight: scene functions and parts that use the layout containers and one theme. */
declare module "limelight/parts" {
  /** The colors and the sizes of all parts. */
  const theme: {
    background: string[]; panel: string[]; text: string; dim: string; accent: string; second: string; code: string;
    title: number; heading: number; body: number; small: number; codeSize: number; fade: number;
  };
  /** Changes values of the theme. Call it before start(). */
  function useTheme(changes: Partial<typeof theme>): void;
  /** Starts a presentation of 1920 by 1080 with the background and the scene fades of the theme. The options go to presentation(). */
  function start(options?: object): void;

  /** An option of each scene function: a note that only the presenter view shows. */
  interface SceneNote { presenterNote?: string }

  /** Adds a scene with a large title and a line of text. */
  function titleScene(name: string, title: string, subtitle?: string, options?: SceneNote): void;
  /** Adds a scene with a heading and a list of points that come in one after the other. */
  function listScene(name: string, title: string, items: string[], options?: SceneNote): void;
  /** Adds a scene with a heading and a block of code with syntax colors. The note is a text beside the code. */
  function codeScene(name: string, title: string, code: string, options?: SceneNote & { language?: string; note?: string }): void;
  /** Adds a scene with a heading and an image. The image becomes smaller if it does not go into the area below the heading. The note is a text beside the image. */
  function imageScene(name: string, title: string, path: string, options?: SceneNote & { note?: string }): void;
  /** Adds a scene with a heading and a table. The rows are lists of texts, and the first row is the header. */
  function tableScene(name: string, title: string, rows: (string | number)[][], options?: SceneNote & { header?: boolean; cellWidth?: number; gap?: number }): void;
  /** Adds a scene with a heading and a diagram of boxes with arrows. A link is a list of two box ids. */
  function diagramScene(name: string, title: string, boxes: { id: string; title: string; text?: string }[], links?: [string, string][], options?: SceneNote & { columns?: number; gap?: number; textWidth?: number }): void;
  /** Adds a scene with a heading and a chart. The kind is "bar" (the default) or "line". */
  function chartScene(name: string, title: string, data: { label: string; value: number }[], options?: SceneNote & { kind?: "bar" | "line"; width?: number; height?: number }): void;

  /** Adds a heading at the top left of a scene. It does not follow the camera. */
  function heading(s: Scene, text: string): TextNode;
  /** Adds a list of points to a scene or a container. Each animation is one step for stagger(): s.stagger(0.5, ...animations). */
  function list(parent: Scene | Group, items: string[], options?: ContainerOptions & { textWidth?: number }): { group: Group; animations: Animation[][] };
  /** Adds a block of code with syntax colors on a panel. */
  function codeBlock(parent: Scene | Group, code: string, options?: ContainerOptions & { language?: string; title?: string; size?: number }): { group: Group; code: TextNode };
  /** Adds a card: a panel with a title and a text. */
  /** Adds a table: rows of texts in columns. The first row is the header. Returns the container and one list of animations for each row. */
  function table(parent: Scene | Group, rows: (string | number)[][], options?: ContainerOptions & { header?: boolean; cellWidth?: number }): { group: Group; animations: Animation[][] };
  function card(parent: Scene | Group, title: string, text?: string, options?: ContainerOptions & { color?: string; textWidth?: number }): Group;
  /** Adds a diagram to a scene: boxes in a grid, and arrows between them that find their own path. The animations show each box, then each arrow. */
  function diagram(s: Scene, options: { boxes: { id: string; title: string; text?: string }[]; links?: [string, string][]; columns?: number; gap?: number; x?: number; y?: number; textWidth?: number }): { boxes: Record<string, Group>; lines: SceneNode[]; animations: Animation[] };
  /** A thing that a character looks at or points at: a node, or a point of the frame. */
  type CharacterTarget = SceneNode | { x: number; y: number } | null;

  /** A character in a scene. Each verb sends an event to the character and returns an animation for play(), thus the script can wait for it. A character with no handler for a verb ignores it. */
  interface Avatar {
    /** The group of the character. An animation of the group moves the character. */
    group: Group;
    /** Sends an event to the character at the cursor, with data of each kind: guide.send("costume", "winter"). An event that the character does not know, and that is not a verb, is an error. */
    send(name: string, data?: unknown): Animation;
    /** Looks in a direction: -1 is left or up, 1 is right or down, and 0 is the center. */
    look(x?: number, y?: number): Animation;
    /** Looks at a node or at a point of the frame, also while that node moves. null stops it. */
    lookAt(target: CharacterTarget): Animation;
    /** Points at a node or at a point of the frame, also while that node moves. */
    pointAt(target: CharacterTarget): Animation;
    /** Lifts an arm to a side. The arm stays there until rest(). */
    point(side?: "left" | "right"): Animation;
    /** Stops the point. */
    rest(): Animation;
    wave(): Animation;
    /** Makes the character jump up and come down. */
    hop(pixels?: number): Animation;
    /** Shows a feeling, such as "happy" or "surprised". The names are those of the character. */
    emote(name: string): Animation;
    /** Changes the costume. The mascot has "hat", "glasses" and "none". */
    costume(name: string): Animation;
  }

  /** What a character gets in its build function, its event handlers and its tick. */
  interface CharacterContext {
    /** The scene of the character. */
    s: Scene;
    /** The group that holds the nodes of the character. */
    group: Group;
    /** The nodes that the build function returned. */
    parts: any;
    /** An object for the values that the character keeps between two ticks. */
    state: any;
    /** The time that the character lives, in seconds. It goes on through each wait of the live presentation. Use it for a timer, and use the time of the tick to write values. */
    clock: number;
    options: any;
    /** The position of the character at its start. */
    home: { x: number; y: number };
    /** A number from 0 to 1. The numbers are a function of the seed option, thus each render gives the same picture. */
    random(): number;
    loudness(time: number): number;
    /** The shape of the mouth at a time: how far it is open and how round it is, each from 0 to 1. */
    mouth(time: number): { open: number; round: number };
    /** True if a sentence sounds at the time. */
    speaking(time: number): boolean;
    /** The place of a node, or of a point of the frame, in the space of the character at a time. */
    place(target: SceneNode | { x: number; y: number }, time: number): { x: number; y: number };
    send(name: string, data?: unknown): Animation;
  }

  /** A handler of an event of a character. With seconds, the script waits that time when it plays the event. */
  type CharacterHandler = ((c: CharacterContext, data: any, time: number) => void) | { seconds?: number; run: (c: CharacterContext, data: any, time: number) => void };

  /** Makes a character from a definition, as a package that a script imports: export const robot = character({ ... }). The build function adds the nodes of the character to c.group and returns them. The on object has a handler for each event: the events of the script, the verbs of a character, and "sentenceStart", "sentenceEnd" and "word" from the speech. The tick function is the clock of the character: Limelight runs it for each frame at the end of the scene, in sequence, after the events of that time. It also runs for a loop at each wait of the scene, thus the character lives while the live presentation waits. The waits option of a character is the length of that loop in seconds, with a default of 8, and 0 for no loop. It reads its state and writes values with set(). The height is the height of the character in its own space, with a default of 400. Returns a function that adds the character to a scene. */
  function character(definition: {
    name?: string;
    height?: number;
    build(c: CharacterContext, options: any): any;
    on?: Record<string, CharacterHandler>;
    tick?(c: CharacterContext, time: number, step: number): void;
  }): (s: Scene, options?: { x?: number; y?: number; height?: number; opacity?: number; layer?: number; seed?: number; [option: string]: unknown }) => Avatar;
  /** Adds an avatar to a scene: a character whose mouth has the shape of each sound of the say() calls of the scene, and whose eyes blink. With no pictures, the avatar is a mascot from shapes in the accent color of the theme. With the options body, mouth and eyes, it is the pictures of the author: the body is one picture, the mouth is a list of pictures from closed to open, and the eyes are a list of two pictures, open and closed. The costumes option has a picture for each costume name. All the pictures have the same size and a clear background, and each one is a layer of the character. The two are characters, with the verbs of each character. The x and the y are the center of the avatar, and the default place is the bottom left of the frame. */
  function avatar(s: Scene, options?: { x?: number; y?: number; height?: number; color?: string; opacity?: number; layer?: number; seed?: number; body?: string; mouth?: string[]; eyes?: string[]; costumes?: Record<string, string>; waits?: number }): Avatar;
  /** Adds a bar chart to a scene or a container. Each animation makes one bar grow. */
  function barChart(parent: Scene | Group, data: { label: string; value: number }[], options?: ContainerOptions & { barWidth?: number }): { group: Group; animations: Animation[][] };
  /** Adds a line chart to a scene. The first animation makes the line grow, and the others show the points. */
  function lineChart(s: Scene, data: { label: string; value: number }[], options?: { x?: number; y?: number; width?: number; height?: number }): { line: SceneNode; animations: (Animation | Animation[])[] };
}
