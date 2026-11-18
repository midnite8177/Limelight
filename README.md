# Limelight

Limelight makes a presentation from a JavaScript script. The script describes scenes, nodes and animations. Limelight draws each frame and writes an MP4.

A script can also set hold marks, where a player stops until the presenter gives an input. The MP4 holds these marks in its `limelight` metadata tag.

Limelight needs the .NET 10 SDK, and `ffmpeg` on PATH. A package needs neither.

After a last scene that fades out, the MP4 ends with 0.25 seconds of only the background. A video player can stop on a frame before the last frame of a file, and that frame must not show the content of the scene.

The render draws the frames on up to eight processor cores, each with its own renderer. A presentation with a video node uses one core for the frames, because a video decodes its frames in sequence.

Limelight uses the libx264 encoder of ffmpeg if the ffmpeg has it. If not, it uses libopenh264, the VideoToolbox encoder of macOS, or the Media Foundation encoder of Windows.

## Outputs

Limelight has two outputs.

1. **A linear MP4.** `render` writes it. It plays in all video players. It plays the scenes in the sequence of the script, with no stop at a mark.
2. **A live presentation.** `compile` writes a bundle file, and `present` shows it in a full-screen player that draws each frame. Ambient videos and audio continue while the playback waits at a mark.

A bundle is small enough to share. It holds each video part as an H.264 file at the size of its node, with only the frames of the part, and each audio part as an Opus file. The live player decodes them itself, thus it needs no ffmpeg. A loop, a seek and the first frame of a video have no delay.

The live player decodes video with the OpenH264 library of Cisco. Limelight downloads that library from Cisco one time, makes sure that its hash is the hash that Cisco publishes, and keeps it in a cache folder.

A bundle is one file. `package` writes a folder for a computer that has no Limelight, no .NET and no ffmpeg: a player program for one platform and the bundle file. If the presentation has video, the player downloads the OpenH264 library from Cisco on its first start, thus that start needs a network connection. With `--include-decoder`, the folder holds the library, and the conditions of Cisco for its binary apply to a person who gives the folder to others. A double click on the player starts the presentation. The player is about 44 MB, because it holds the .NET runtime.

A player for linux-arm64 does not start in a Parallels virtual machine on a Mac with Apple silicon. Parallels tells the guest that the processor has SVE2, which it does not have, and the .NET runtime in the player then fails with an illegal instruction. Parallels describes this fault: https://kb.parallels.com/en/131179

`bench` draws each frame of a script or a bundle and prints the draw time. Use it to see if a presentation keeps its frame rate on a computer.

The preview plays a prepared copy of each video part from a cache folder, with the same decoder as the live player. The first open of a script makes the copies, which needs about one second for the examples. After that, a loop, a seek and a step back have no delay. A source part longer than two minutes stays on ffmpeg, and it can stop for a moment at a loop or a seek.

The preview and the live player write a line such as `Late frame: 204 ms at 3.00 seconds.` to the terminal when a frame needs more time than the frame budget.

`preview` is for work on a script. It runs the script again at each save. `present` does not run a script when it opens a bundle.

## Commands

```bash
alias limelight='dotnet run --project src/Limelight.Cli --'

limelight preview examples/hello.js            # a window that reloads the script on save
limelight render examples/hello.js -o out/hello.mp4
limelight render examples/media.js -o out/media.mp4   # an image, two video nodes, music and a sound
limelight preview examples/space.js            # a scene that stays alive while it waits for an input
limelight preview examples/menu.js             # a menu with a choice: press 1, 2 or Q
limelight preview examples/cube.js             # a cube that turns, with a video on each face
limelight preview examples/templated.js        # scenes from templates in a shared file
limelight preview examples/camera.js           # a camera that goes across a large diagram
limelight preview examples/look.js             # gradients, shadows and blur
limelight preview examples/layout.js           # rows, columns and a card with no pixel positions
limelight preview examples/code.js             # code with syntax colors in three languages
limelight preview examples/change.js           # a narrated change to a function
limelight preview examples/parts.js            # six scenes from the library of parts
limelight preview examples/moves.js            # transitions, and a title that moves between scenes
limelight render examples/promo.js             # the video about Limelight, with a Kokoro voice and music
limelight preview examples/avatar.js           # a mascot whose mouth follows the voice
limelight preview examples/character.js        # a character as a package: she walks, points and changes her costume
limelight preview examples/layers.js           # a card that comes to the front, and a moon that goes behind a planet
limelight preview examples/shader.js           # a background that a shader draws
limelight preview examples/terminal.js         # a terminal that types commands
limelight preview examples/formula.js          # a formula in the LaTeX language
limelight present examples/quiz.js             # a quiz with a score: press the key of an answer
limelight render examples/narrated.js -o out/narrated.mp4   # a presentation with a voice
limelight render examples/explainer.js --captions -o out/limelight-explainer.mp4   # a video of 90 seconds that explains Limelight
limelight compile examples/space.js -o out/space.limelight
limelight package examples/space.js --target win-x64 -o out/space-windows
limelight present out/space.limelight           # full screen; Space continues, Left goes back, Escape closes
limelight bench out/space.limelight             # the draw time of each frame
limelight thumbnail examples/promo.js           # the thumbnail of the video, as a PNG
limelight voices en_US                          # the Piper voices for say()
limelight voices kokoro                         # the voices of the Kokoro model
limelight outline examples/outline.md           # a first script from a Markdown outline
limelight sheet examples/hello.js -o out/sheet.png
limelight frame examples/hello.js --at 1.5,2.3 -o out/hello.png
limelight check examples/explainer.js           # find layout faults with no picture
limelight inspect examples/hello.js
limelight inspect examples/hello.js --at 1.5
limelight review examples/explainer.js           # one report for an LLM, and a sheet of frames
limelight diff examples/hello.js -o out/diff.png # the scenes that changed since the last commit
```

## The script

```js
presentation({ width: 1280, height: 720, fps: 30, background: "#101820" });

scene("intro", s => {
  const title = s.text("Limelight", { x: 640, y: 400, size: 120, opacity: 0 });
  s.play(title.to({ opacity: 1, y: 340 }, 0.8, "easeOutCubic"));
  s.wait(1);
  s.waitForInput();
});
```

- `s.text(text, options)`, `s.rect(options)` and `s.ellipse(options)` add a node to the scene. The position of a node is its center.
- Text uses the Inter typeface, which is inside Limelight, thus text has the same shapes and the same layout on each platform. `bold: true` uses the bold weight. `mono: true` uses the JetBrains Mono typeface, for code. `font: "assets/MyFont.ttf"` uses a font file.
- A line break (`\n`) in a text starts a new line. `align: "left"` puts the left edge of each line at `x`, and `align: "right"` the right edge. `width` sets where a long line goes on to a new line at a space. `lineHeight` sets the distance between lines. A caption that is wider than 90 % of the frame also goes on to a new line, and its lines get about the same width. A line break (`\n`) in a caption starts a new line in the picture and in the subtitle stream.
- `s.rect()` and `s.ellipse()` accept `radius` for round corners, and `stroke` with `strokeWidth` for an outline. `fill: "none"` gives a node with only an outline.
- `s.line({ x1, y1, x2, y2, thickness, arrow: true })` adds a line, with an arrow head at its end if you ask for one. An animation of `progress` from 0 to 1 makes the line grow from its start.
- An animation can also change `width`, `height` and `fill`: `bar.to({ width: 800, fill: "#b7f04a" }, 1.5)`.
- `s.image(path, options)` adds an image. The path is relative to the script. With no size, the node has the size of the image. With only `width` or only `height`, the other side keeps the shape.
- `s.video(path, options)` adds a video that starts its playback at the cursor. `start` and `end` select a part of the source in seconds. With `loop: true`, the part starts again at its end. With no loop, the last frame stays.
- `s.video(path, { audio: true })` also plays the audio of the video. That audio stops at the end of the scene.
- `s.audio(path, options)` adds an audio clip at the cursor. The file can be an audio file or a video file. The clip does not move the cursor, and it can continue into the subsequent scenes. The options are `volume`, `fadeIn`, `fadeOut`, `start`, `end`, `loop` and `duration`. A clip with a loop and no duration plays to the end of the presentation.
- `node.to(properties, seconds, easing)` makes an animation. The properties are `x`, `y`, `z`, `layer`, `opacity`, `scale`, `rotation`, `rotationX`, `rotationY`, `width`, `height`, `fill`, `stroke`, `progress` for a line, and `reveal` for a text.
- `s.play(...animations)` starts the animations at the same time, then moves the cursor to the end of the longest one.
- `text.lineBox(index)` gives the center and the size of one line of a text node, and `text.box()` those of the full text. A rectangle that gets the object covers the line: `s.rect({ ...code.lineBox(2), fill: "#2c4a2c" })`.
- An animation of `reveal` from 0 to 1 types a text on the screen. `text.revealFor(2)` gives the value that shows two lines.
- `anchor: "left"` puts the left edge of a rectangle, an ellipse, an image or a video at its position, thus an animation of the width makes a bar grow to the right. The other values are `right`, `top`, `bottom`, `center` and the four corners such as `top-left`.
- An image and a video also accept `radius`, `stroke` and `strokeWidth`. An animation can change the `stroke` color.
- `s.line({ points: [[x, y], [x, y], [x, y]], arrow: true })` adds a line with corners.
- `s.all(...animations)` makes one animation that runs its animations together, and `s.sequence(...animations)` one that runs them one after the other. A list in a stagger is one step: `s.stagger(0.3, [dotA, textA], [dotB, textB])`.
- `animation.delay(seconds)` makes an animation start later: `s.play(a.to({ x: 100 }, 1).delay(0.5))`.
- `s.stagger(seconds, ...animations)` starts the animations one after the other, with that time between two starts.
- `scene("name", { fadeIn: 0.4, fadeOut: 0.4 }, s => { ... })` fades a scene in from the background color and out to it. The fade out comes after the last call of the body. `presentation({ fadeIn, fadeOut })` sets the two for all scenes.
- `s.wait(seconds)` moves the cursor.
- `s.background(() => { ... })` runs its body and then puts the cursor back, thus the things of the body run while the script continues. `s.background(() => s.play(frame.to({ rotationY: 360 }, 6)))` before `frame.terminal(steps)` turns a group while its terminal types. A sentence in a background body sounds during a long animation. A scene does not end before the end of its background bodies. A body cannot have a wait for an input, a choice or a jump.
- `s.waitForInput()` sets a hold mark at the cursor. The playback stops there until the presenter gives an input.
- A script puts a wait before a hold mark or a choice mark, thus a viewer of the MP4 has the time to read. The live player and the preview do not play that wait: they go to the mark as soon as the picture is still. The picture is not still while an animation runs, while a scene fades in, while a sentence sounds, and while a video plays.
- `s.loopUntilInput(() => { ... })` records its body as a loop. The playback does the loop again and again. After the input, the playback completes the loop and continues. Make the end of the body equal to its start, thus the loop has no visible seam.
- A node can also change `z`, `rotationX` and `rotationY`. A positive `z` is nearer to the viewer, thus the node is larger. `rotationX` turns the node around its horizontal axis, and `rotationY` around its vertical axis. `presentation({ perspective: 1400 })` sets the distance from the viewer to the frame. A small distance gives a strong perspective.
- `gradient: ["#b7f04a", "#3fa7d6"]` fills a rectangle, an ellipse, a text or a line with a gradient. `gradientAngle` sets its direction, and `radial: true` makes it go from the center to the edge. `presentation({ background: ["#0b1020", "#1b2a4a"] })` gives a gradient background.
- `shadow: { y: 12, blur: 30, opacity: 0.5 }` puts a shadow below a node. A shadow with a color and no offset is a glow.
- An animation of `blur` from 20 to 0 brings a node into focus. `backdropBlur: 28` on a rectangle with a low opacity makes the picture below it soft, for a panel of frosted glass.
- `s.code(source, { language: "csharp" })` adds code with syntax colors, in the monospace typeface. The languages are `js`, `ts`, `csharp`, `python` and `json`. A `theme` option replaces the color of a token kind.
- `s.codeChange([before, after], options)` adds code that changes. `s.play(code.next(1))` goes to the next version: each line that is in the two versions moves to its new place, the other lines fade out, and the new lines fade in with a mark behind them. `examples/change.js` explains a change to a function with a voice.
- `spans: [{ start: 0, end: 5, fill: "#ffb000", bold: true }]` gives a part of a text node its own color or weight.
- `s.row(options, body)`, `s.column(options, body)` and `s.grid(options, body)` are layout containers. The body adds the nodes, and a node in a container needs no `x` and no `y`. The options are `gap`, `padding`, `align`, a fixed `width` or `height` with `justify`, `columns` for a grid, and a `background` rectangle that gets the size of the container. A container can hold a container. `examples/layout.js` has no pixel position for its content.
- `node.box()` gives the box of a node in the space of its parent, and `node.sceneBox()` in the space of the scene. A line between two nodes uses the scene boxes. `s.width` and `s.height` are the size of the frame.
- `s.camera` is the camera of the scene. `s.play(s.camera.to({ x: 400, y: 300, zoom: 2 }, 1))` puts that point of the scene at the center of the frame, at two times its size. The camera also has a `rotation`. A node with `fixed: true`, such as a heading, keeps its place while the camera moves.
- A node has a `layer`, which sets its place in the draw sequence. The default is 0. A node with a larger layer draws above a node with a smaller layer, and nodes with the same layer keep the sequence of the script. `card.to({ layer: 1 }, 0)` brings a card to the front at that moment, and a negative layer puts a node behind the others. A layer applies between the nodes of one scene, or between the nodes of one group. A group with a layer brings all its nodes with it. `examples/layers.js` shows the two.
- `s.group(options)` adds a group. The position and the rotation of its nodes are relative to the group, thus the nodes move and turn as one. If one of its nodes has a `z`, a `rotationX` or a `rotationY`, a group draws its nodes from the farthest to the nearest. If not, the nodes keep the sequence of the script. In the two cases, the layer of a node comes first. Six nodes in a group make a cube, and each face can be a video. A group has the same functions as a scene to add nodes: `g.rect()`, `g.video()`, `g.group()`.
- Each node accepts `only: "live"`, which shows the node only in the live presentation, and `only: "video"`, which shows it only in the MP4. Use `only: "live"` for text that names a key.
- `s.caption(text, seconds)` starts a caption at the cursor. It does not move the cursor. With no duration, the caption shows until the subsequent caption or the end of the scene. `s.caption("")` stops the current caption.
- `s.choice({ 1: "details", 2: "summary" })` sets a choice mark. The playback stops there until the presenter presses one of the keys, then it goes to the scene of that key. A key is one letter or one digit.
- `s.goTo("menu")` sets a jump mark, which sends the playback to the start of a scene. Put it at the end of a scene. A scene with no `goTo` continues with the scene that follows. Audio that sounds before and after a choice or a jump continues with no break.
- `s.video(path, { loop: true, ambient: true })` makes a video that continues to play while the playback waits at a mark. Audio clips also continue at a mark.
- The easing names are `linear`, `easeInCubic`, `easeOutCubic` and `easeInOutCubic`.

## Templates

A template is a JavaScript function that adds nodes or a full scene. A script imports templates from a different file, with a path relative to the script:

```js
import { titleScene, listScene } from "./templates/slides.js";

titleScene("title", "Templates", "A scene is a function call.");
listScene("why", "Why templates", ["The first point.", "The second point."]);
```

- `examples/templates/slides.js` has three templates, and `examples/templated.js` uses them.
- The preview runs the script again when an imported file changes.
- An error in an imported file names that file and its line.
- An asset path in a template is relative to the script, not to the template file.
- A script runs as a JavaScript module, thus it is in strict mode.

## Narration

```js
s.say("This presentation has a voice.", () => {
  s.play(title.to({ opacity: 1 }, 0.9));
});
```

- `s.say(sentence)` makes the speech of the sentence, shows the sentence as a caption while it sounds, and moves the cursor to the end of the speech plus a pause. The words thus set the timing of a scene.
- The body of a `say` call runs at the start of the sentence, thus its animations run while the sentence sounds.
- A cue starts a function when the voice says a word: `s.say("First the {box} comes in.", { box: () => s.play(box.to({ opacity: 1 }, 0.4)) })`. The braces are not in the speech and not in the caption. The cue `{arrow|the long arrow}` has a name that is not its word. Limelight estimates the time of a word from the sound, with an error of about 0.1 seconds.
- On macOS and Windows, the speech comes from the speech program of the computer: `say` on macOS, and the speech of Windows. On Linux, the speech comes from the piper engine, because `espeak-ng` sounds like a machine. If Linux has no network connection for the download and has `espeak-ng`, Limelight uses `espeak-ng`. `presentation({ speech: "espeak-ng" })` selects it directly. `presentation({ voice: "Samantha", speechRate: 180 })` sets the voice and the rate.
- `presentation({ speech: "piper" })` makes a natural voice on each platform with no setup. Piper is a neural network that runs on the processor of the computer. `voice: "en_GB-alan-medium"` selects a voice, and the default is `en_US-kristin-medium`, whose recordings are in the public domain. Each voice has its own license, and some do not permit a commercial use: the voices of `lessac`, `ryan` and `hfc`. `limelight voices license <name>` prints the license of a voice, and Limelight prints a caution when a script uses one of those voices. On the first use, Limelight downloads the speech program of sherpa-onnx, about 20 MB, and the voice, about 64 MB. It keeps them in a cache and runs the program as a separate process.
- `presentation({ speech: "kokoro", voice: "bm_fable" })` makes the most natural voice. Kokoro is a newer neural network than Piper, with the Apache 2.0 license. One model holds 54 voices in nine languages, and `limelight voices kokoro` prints them. The first letter of a name is the language: `a` is English of the United States, and `b` is English of Great Britain. Limelight downloads the model on its first use, which is 350 MB. The first speech of each sentence takes about four seconds, then the cache holds it.
- `voice: "./my-voice"` uses a Piper voice from a folder, relative to the script, for a voice that you trained. See "Your own Piper voice" below.
- `limelight voices` prints the Piper voices, and `limelight voices en_US` prints only the voices with that text in their names.
- `presentation({ speech: "none" })` makes no speech. A `say` call then keeps the caption and takes its duration from the number of words, thus the script runs on each computer.
- `presentation({ speech: "my-engine --out {out}" })` uses a command as the engine. The command gets the sentence in the environment variable `LIMELIGHT_TEXT` and on its standard input, and it writes an audio file to the path at `{out}`.
- The audio of each sentence goes into a cache, thus a sentence that did not change makes no speech again. The cache is the folder `speech` in the data folder of Limelight, beside the voices. A restart of the computer does not empty it. Delete the folder to make all the speech again.
- A long talk is not a problem for the time limit of a script. The time that Limelight needs for the speech and for the speech files does not count for that limit.
- Only two speech programs run at one time on the computer, for all Limelight programs together. Each one loads a model of some hundred megabytes, thus more checks at the same time are not faster: they wait for a free place.
- Music goes down under speech. While a sentence sounds, each other audio clip has 35 % of its volume, and it comes back after the sentence. `presentation({ duck: 0.2 })` sets that part, and `duck: 1` on a clip keeps its volume.
- `presentation({ loudness: -16 })` gives the audio of the MP4 one loudness level, in LUFS. -16 is a usual value for a video on the web.
- `examples/narrated.js` is a presentation of 15 seconds with four sentences.

## The library of parts

```js
import { start, titleScene, listScene, codeScene, diagramScene, chartScene } from "limelight/parts";

start();
titleScene("title", "Parts", "A presentation in thirty lines.");
listScene("why", "Why parts", ["Each scene is one call.", "The layout needs no pixel positions."]);
diagramScene("flow", "A diagram", [{ id: "a", title: "Script" }, { id: "b", title: "Timeline" }], [["a", "b"]]);
chartScene("bars", "A bar chart", [{ label: "720p", value: 1.2 }, { label: "1080p", value: 4.2 }]);
```

- The library is inside Limelight. A script imports it by the name `limelight/parts`, from each folder.
- The scene functions are `titleScene`, `listScene`, `codeScene`, `imageScene`, `tableScene`, `diagramScene` and `chartScene`. Each one adds a full scene with a hold mark at its end.
- The parts are `heading`, `list`, `table`, `card`, `codeBlock`, `diagram`, `barChart` and `lineChart`. A part goes into a scene or into a container of the script, and it returns its animations.
- The arrows of a diagram find their own path: a straight line between two boxes in one row or one column, and a line with corners between other boxes.
- A scene function gives the audience the time to read its texts: about one second for each three words, after the content is complete.
- `useTheme({ accent: "#ff5a5f" })` changes the colors and the sizes of all parts.
- `examples/parts.js` has six scenes in 18 lines.

## Your own voice

```bash
limelight record talk.js       # a window shows each sentence, and the microphone records it
```

```js
presentation({ speech: "recorded" });
```

- `limelight record` shows each sentence of the `say` calls that has no recording. Press `Space`, say the sentence, and press `Space` again. `P` plays the recording, `Enter` goes to the next sentence, and `Space` records the sentence again.
- Limelight removes the silence before and after your voice, makes a quiet voice louder, and writes one WAV file for each sentence into the folder `voice` beside the script. `recordings: "takes"` in the presentation selects a different folder.
- To hear the recordings with no change of the script, give the engine to a command: `limelight preview talk.js --speech recorded`. `--speech` replaces the speech engine of the script for each command.
- `presentation({ speech: "recorded" })` uses the recordings in place of a speech program. The timing of each sentence then comes from your voice, and a cue in a sentence finds its word in your recording.
- The name of a file comes from its sentence. A sentence that did not change keeps its recording, and after a change of the script, `limelight record` asks only for the new sentences. `--all` records each sentence again.
- A sentence with no recording has no speech: it keeps its caption and a duration from the number of its words. Thus you hear which sentences are not recorded.
- The file `sentences.json` in the folder tells which file has which sentence.
- The operating system asks for permission to use the microphone at the first record.

## Your own Piper voice

A Piper voice is a folder with three things: a model file with the extension `.onnx`, the file `tokens.txt`, and the folder `espeak-ng-data`. `presentation({ speech: "piper", voice: "./my-voice" })` uses such a folder, and Limelight does not download it.

To make a voice from your own speech:

1. Record your voice with the text of each recording. About one hour of clean audio gives a good result when you start from a voice that exists.
2. Train the voice with the Piper project, from a voice that exists. This needs a computer with a good graphics card. The procedure is in https://github.com/OHF-Voice/piper1-gpl.
3. Export the model to the ONNX format, as the Piper procedure tells you.
4. Prepare the model for the speech program of sherpa-onnx. The procedure is in https://k2-fsa.github.io/sherpa/onnx/tts/piper.html. It adds data to the model and writes `tokens.txt`.
5. Put the model, `tokens.txt` and a copy of `espeak-ng-data` into one folder. A voice that Limelight downloaded has that data: look in the `voices` folder of the Limelight cache.

No person tested steps 1 to 4 with Limelight. Limelight only needs the folder of step 5.

## State in a live presentation

```js
presentation({ state: { score: 0 } });

scene("question", s => {
  s.text("Score: {score}", { x: 1700, y: 120, size: 44 });
  // ...
  s.choice({ a: { scene: "next", add: { score: 1 } }, b: "next" });
});

scene("result", s => {
  s.waitForInput();
  s.goTo("perfect", { if: { score: { atLeast: 3 } } });
  s.setState({ score: 0 });
  s.goTo("question");
});
```

- The state of a live presentation is a set of variables with numbers. `presentation({ state: { score: 0 } })` gives each variable its start value.
- A key of a choice works before the playback is at the choice mark: if that mark is the next mark of the scene, the playback goes to it immediately.
- A key of a choice changes variables: `{ scene, set, add }` in place of a scene name. `s.setState({ score: 0 })` and `s.addState({ score: 1 })` change variables when the playback passes that place.
- A text shows the value of a variable at the place of its name in braces: `"Score: {score}"`.
- `s.goTo(scene, { if: { score: { atLeast: 3 } } })` goes to the scene only if each test passes. The tests are `is`, `not`, `atLeast`, `atMost`, `moreThan` and `lessThan`, and a number alone is a test for that value. If a test does not pass, the playback continues after the mark.
- The marks at one place have the sequence of the script: a state change after a `goTo` with a condition occurs only if that `goTo` did not go.
- A move with no playback, such as the scene overview or the Back key, does not change the state. A new start of the presentation gives each variable its start value.
- The MP4 has no state: it shows the start values, and a `goTo` with a condition does not go. The MP4 of a recorded talk has the state of that talk.
- `examples/quiz.js` is a quiz with a score.

- **A node for a state.** `s.text("Well done!", { when: { score: { atLeast: 3 } } })` shows the node only if the condition passes. The tests are those of a jump. A group with a condition shows or hides all its nodes, thus a character has a crown when the score is high. An event of a character is a part of the recorded timeline, thus a character cannot start an animation for an answer. For that, put the reaction into the scene that the answer goes to.

## A terminal

```js
s.terminal([
  "$ limelight render talk.js",                       // a command that the terminal types
  "Wrote talk.mp4: 1275 frames, 42.5 seconds.",       // lines that a program prints
  { print: "Done.", color: "#3fb950" },
  { wait: 1 },
  { clear: true },
], { title: "talk", columns: 70, rows: 10, size: 32 });
```

- A group has the terminal function also: `g.terminal(session, options)` adds a terminal at the center of the group, thus a terminal can be a part of a larger node that moves and turns.
- `s.terminal(session, options)` adds a terminal that plays a session, and moves the cursor to the end of the session. The terminal is a panel with one text node for each line, thus the text is sharp at each size, and a bundle needs no new data.
- A step is a text or an object. A text that starts with `$ ` is a command that the terminal types, one character after the other. Each other text is output. `{ type }`, `{ print, color }`, `{ wait }` and `{ clear }` are the same steps with options.
- A full terminal moves its lines up. A line that is longer than the terminal is wide continues on the next line.
- The session can also be a file from the asciinema program: `s.terminal("demo.cast", { speed: 2 })`. It plays with the times of the record and the colors of the output. `maxIdle` is the longest wait in seconds, with a default of 2.
- A recorded session must be a sequence of lines. A program that draws on the full screen, such as an editor, does not show correctly.
- The terminal is a group: `const t = s.terminal(steps, { opacity: 0 })`, then `t.to({ opacity: 1 }, 0.5)`.
- `examples/terminal.js` has a session of three commands.

## Shaders

```js
const back = s.shader(`
  uniform float2 iResolution;
  uniform float iTime;
  half4 main(float2 position) {
    float2 uv = position / iResolution;
    return half4(uv.x, 0.5 + 0.5 * sin(iTime), uv.y, 1.0);
  }`);
```

- `s.shader(code, options)` adds a rectangle that a shader draws. A shader is a small program in the shader language of Skia that gives the color of each pixel. With no size, the rectangle is the full frame, thus a shader is a background. It has the options of a rectangle: a position, a size, a radius, an opacity and an outline.
- A shader can read `iResolution` (the size of the rectangle), `iTime` (the seconds since the node started) and `iValue` (a number that the script changes: `back.to({ value: 1 }, 2)`).
- The time of a shader continues while the playback waits at a mark, thus a scene is alive while the presenter talks.
- A shader runs on the processor, thus Limelight draws it at half of its size and scales the result. A smooth shader does not show that. Run `limelight bench` on a script with a shader, to make sure that the live player has no late frame.
- Shader code that is not correct is an error with the message of the shader compiler and the line of the script.
- `examples/shader.js` has a background of waves.

## Formulas

```js
s.formula(String.raw`x = \frac{-b \pm \sqrt{b^2 - 4ac}}{2a}`, { size: 110 });
```

- `s.formula(tex, options)` adds a formula in the LaTeX language. `size` is the size of its text in pixels, with a default of 64, and `fill` is its color. `inline: true` gives the small form of a formula in a line of text.
- Write the formula with `String.raw`, thus each backslash stays as it is. In a usual JavaScript text, write each backslash two times.
- A formula is an image node. It goes into a container, and it has the animations of an image.
- A formula that is not correct is an error with the message of the formula library and the line of the script.
- The MathJax library does the work. On the first formula, Limelight downloads it from the npm registry, 8.5 MB, makes sure that its hash is correct, and keeps it in a cache. Limelight runs it inside a script engine of its own. A script with no formula needs no download.
- `examples/formula.js` has a formula with its steps.

## SVG files

`s.image("logo.svg", { width: 600 })` shows an SVG file. An SVG file has shapes and no pixels, thus it is sharp at each size.

- With no size, the image has the size of the SVG file in its own units.
- Limelight changes the file into a PNG with two pixels for each pixel of the node, thus the picture stays sharp when an animation makes the node two times larger.
- A bundle holds that PNG. The live player thus has no SVG code, and its size does not change.
- An animation in an SVG file does not play.

## Springs and curves

- An animation has an easing: `box.to({ scale: 1 }, 0.6, "spring")`. `spring` and `easeOutElastic` swing around the end value, `easeOutBack` goes past the end and comes back, `easeInBack` goes back before it moves, and `easeOutBounce` bounces as a ball on a floor. The other easings are `linear` and the `Quad` and `Cubic` families, each with `easeIn`, `easeOut` and `easeInOut`.
- A script defines its own easing with `cubicBezier(x1, y1, x2, y2)`: `box.to({ x: 900 }, 0.8, cubicBezier(0.2, 0.8, 0.2, 1))`. The four numbers are the two control points of a curve from (0, 0) to (1, 1), as the graph editor of a motion program and the transition of CSS give them. A second or a fourth number of more than 1 makes the value go past its end. `steps(count)` goes to the end in equal steps with no move between them, for a clock hand or a counter.
- `dot.along([{ x: 600, y: 200 }, { x: 900, y: 500 }], 2)` moves a node along a smooth curve, from its position through each point. The node has the same speed on all of the curve, and the easing changes that speed.

## Rich text

A text node reads three marks in its text, thus one text has words with a different weight, typeface or color.

```js
s.text("A **bold** word, `s.play()` as code, and a [green](#b7f04a) word.", { size: 48, width: 900 });
```

- `**words**` gives the bold weight, `` `words` `` gives the code typeface, and `[words](#b7f04a)` gives a color.
- A mark can be in a mark: `**bold [and red](#ff0000)**`. The text of a code mark stays as it is.
- The marks work with the `width` option: a text that goes on to a new line keeps each mark at its words.
- A backslash before a mark makes it a normal character: `\*\*not bold\*\*`. In a JavaScript text, write each backslash two times. A mark with no end stays in the text.
- `rich: false` shows the marks as they are. A text in the code typeface (`mono: true`), a code node and a text with the `spans` option do not read the marks.
- The list, the card and the table of the library of parts use text nodes, thus they read the marks also. An outline in Markdown gives bold words and code words to its scenes.
- A rich text shows the value of a state variable, as each text does: `s.text("Score: **{score}**")`.

## A clip and blend modes

A group can cut its nodes at the edge of a shape, and each node can mix its colors with the picture below it.

```js
const card = s.group({ x: 960, y: 540, clip: { width: 0, height: 400, radius: 40 } });
card.image("assets/photo.png", { width: 900 });
s.play(card.to({ clipWidth: 900 }, 0.8));          // the picture comes out from its center

s.ellipse({ x: 960, y: 540, width: 600, height: 600, fill: "#3fa7d6", blend: "add" });   // light
```

- `clip: { width, height }` on a group shows only the parts of its nodes that are in the shape. The shape is a rectangle around the position of the group. `radius` gives it round corners, `ellipse: true` makes it an ellipse, and `x` and `y` move its center.
- The shape moves and turns with the group, in 3D also.
- An animation changes the shape with the properties `clipX`, `clipY`, `clipWidth` and `clipHeight`. An animation of `clipWidth` from 0 shows the content from its center. An animation of `clipX` together with `clipWidth` shows it from one side.
- Only a group has a clip. To cut one node, put it into a group.
- The check knows the clip: a text that the clip hides fully has no finding, and a text that the clip cuts has the finding `cut`, but not while an animation opens or closes the clip.
- `blend` on each node sets the way its colors mix with the picture below it: `add` and `screen` make the picture brighter, for light and glow, and `multiply` makes it darker. The others are `overlay`, `lighten` and `darken`. A group with a blend mode mixes all its nodes as one picture.

## Lottie animations

A Lottie file is an animation of shapes that After Effects and other design programs export as JSON. `s.lottie(path, options)` plays one as a node.

```js
s.lottie("assets/spin.json", { x: 960, y: 540, width: 400, loop: true });
```

- The animation starts at the cursor. With no size, the node has the size of the animation. It draws as shapes, thus it is sharp at each size.
- The options `start`, `end`, `loop` and `ambient` work as they do for a video. With no loop, the last frame stays.
- The node has the options and the animations of an image: a radius, an outline, a shadow, an opacity, a rotation.
- A bundle holds the file, and the player plays it.
- Skia plays the file with its Skottie module. It plays most files, but not each effect of After Effects: look at the result.
- Read the license of a file from a library on the internet before you publish a video with it.
- `examples/assets/spin.json` is a small file that a person wrote, as a test.

## Motion blur

`presentation({ motionBlur: true })` gives the MP4 a motion blur. A node that moves fast then shows as a blur along its move, as a film camera gives, and a fast move looks smooth.

- The value `true` is the shutter of a film camera, which is open for half of the time of a frame. A number from 0 to 1 sets that part: `motionBlur: 1` gives a long blur.
- A frame with motion blur is the average of some pictures. A long move uses more pictures, 16 at most, thus the blur has no steps that a person sees in a video.
- Only a frame in which a node or the camera moves has the blur. A change of the opacity or of a color is not a move.
- Such a frame takes longer to draw, thus a render with motion blur takes more time.
- The live player and the preview show no motion blur, because they must keep the frame rate.

## The letters and the words of a text

`s.split(text, options)` adds a text as a group of parts: one text node for each letter, each word or each line. The picture is the picture of `s.text()` with the same options, and each part has its own animation.

```js
const title = s.split("Limelight", { x: 960, y: 400, size: 200, bold: true });
s.play(title.in({ y: 80, opacity: 0, scale: 0.5 }, { each: 0.05, easing: "spring" }));
s.wait(2);
s.play(title.out({ y: -60, opacity: 0 }, { order: "center" }));
```

- `by: "word"` or `by: "line"` makes one part for each word or each line. The default is one part for each letter.
- `title.in(from, options)` brings each part in, one after the other. Each part starts at the given values and ends at its own values. The `x` and the `y` are distances from the place of the part. The parts are not visible before the animation, thus the text needs no `opacity: 0`.
- `title.out(to, options)` sends each part out.
- The options are `each` (the time between two starts, 0.04 seconds), `seconds` (the duration for one part, 0.5), `easing`, and `order`: `start`, `end`, `center`, `edges` or `random`.
- `title.parts` is the list of the parts. Each one is a text node: `s.stagger(0.1, ...title.parts.map(part => part.to({ fill: "#b7f04a" }, 0.3)))`.
- The group is a node, thus `title.to({ rotation: 5 }, 1)` turns all the parts as one. A group has the function also: `g.split(text, options)`.
- A text of parts accepts the `width`, `align` and `lineHeight` options of a text. It has no spans.
- `node.from(properties, seconds, easing)` works for each node: the animation starts at the given values and ends at the values that the node has. `s.play(box.from({ y: 1200, opacity: 0 }, 0.6))` brings a box in from below the frame.

## Moves between scenes

```js
scene("title", { transition: "push" }, s => {
  s.text("Limelight", { id: "title", x: 960, y: 480, size: 220 });
  s.wait(2);
});
scene("points", s => {
  s.text("Limelight", { id: "title", x: 230, y: 120, size: 72 });
  // ...
});
```

- A transition is an option of the scene that it leaves. It shows the last frame of that scene together with the start of the scene that follows. The transitions are `dissolve`, `push`, `wipe` and `zoom`, and `transitionTime` sets the duration, with a default of 0.6 seconds.
- `presentation({ transition: "dissolve" })` sets the transition of each scene. `scene("a", { transition: "none" }, ...)` gives one scene no transition.
- A scene with a transition has no fade out, and the scene that follows has no fade in.
- A node with an `id` moves from the node with the same `id` in the scene before. At the start of its scene it has the position, the size and the color of that other node, and it gets its own values in the `moveTime`, with a default of 0.6 seconds. Use it for a title or a picture that stays while its scene changes.
- A node with an `id` moves only if the script makes it at the start of its scene. The move looks best between two scenes with no transition and no fade.
- `examples/moves.js` shows a shared title and the four transitions.

## An avatar

An avatar is a character on the screen whose mouth follows the voice. The library of parts has one.

```js
import { start, avatar } from "limelight/parts";
start({ speech: "kokoro" });

scene("hello", s => {
  const guide = avatar(s, { x: 420, y: 640, height: 520 });
  const chart = s.rect({ x: 1300, y: 500, width: 500, height: 300 });
  s.say("Hello! I am the mascot of Limelight.", () => s.play(guide.wave()));
  s.say("Look at this {chart}.", { chart: () => s.play(guide.lookAt(chart), guide.pointAt(chart)) });
  s.play(guide.costume("hat"));
  s.play(guide.rest(), guide.hop());
});
```

- With no pictures, the avatar is a mascot from shapes in the accent color of the theme. It needs no file, and it is sharp at each size.
- The mouth has the shape of the sound: open for an a, round for an o, closed for an m, a b and a p. Limelight estimates the sounds from the letters of each word, the time of each word and the loudness, because the speech program does not give the time of each sound. The estimate is good for English and less good for a language with a different alphabet.
- The eyes blink at times that look random, the body breathes, and the mascot looks around while no sentence sounds.
- `guide.lookAt(node)` and `guide.pointAt(node)` follow a node also while that node moves, because the mascot finds the place of the node in each frame. A point `{ x, y }` of the frame works also.
- The other verbs are `look(x, y)`, `point(side)`, `rest()`, `wave()`, `hop()`, `emote(name)` and `costume(name)`. The mascot has the costumes `hat`, `glasses` and `none`. Each verb returns an animation for `s.play`.
- `guide.group` is the group of the avatar: `s.play(guide.group.to({ x: 1500 }, 0.8))` moves the character.
- **Your own pictures.** `avatar(s, { body: "guide/body.png", mouth: ["guide/m0.png", "guide/m1.png", "guide/m2.png"], eyes: ["guide/open.png", "guide/closed.png"], costumes: { hat: "guide/hat.png" } })` makes an avatar from layers. All the pictures have the same size and a clear background. The mouth list goes from closed to open, and the avatar shows the picture for the shape of each sound. It is a character as the mascot is: it blinks, it breathes, it lives in a wait, and it has the verbs `hop()` and `costume(name)`. It ignores the other verbs, because a flat picture has no arm and no pupil. For a figure with more life, write a package.
- The avatar lives while the live presentation waits at a mark: it blinks, breathes and looks around.
- `examples/avatar.js` shows the mascot.

## A character as a package

A character is a module that a script imports. A person can give it arms, legs, hair and its own behavior, and each script uses it with the same verbs.

```js
// characters/robot/index.js
import { character } from "limelight/parts";

export const robot = character({
  name: "the robot",
  height: 400,                                   // the height of the character in its own space

  build(c, options) {                            // add the nodes to c.group, and return them
    const head = c.group.image("head.png", { y: -120, width: 200 });   // a path is relative to this file
    const arm = c.group.group({ x: 90, y: 0 });
    arm.line({ x1: 0, y1: 0, x2: 0, y2: 120, thickness: 24 });
    return { head, arm };
  },

  on: {                                          // the events of the character
    costume: (c, name, time) => { c.state.costume = name; },
    lookAt: (c, target) => { c.state.target = target; },
    dance: { seconds: 2, run: (c, data, time) => c.s.play(c.group.to({ rotation: 360 }, 2)) },
    sentenceStart: (c, sentence, time) => { c.state.nod = time; },
  },

  tick(c, time, step) {                          // the clock of the character: one call for each frame
    const to = c.state.target ? c.place(c.state.target, time) : { x: 0, y: 200 };
    c.parts.arm.set({ rotation: Math.atan2(to.y, to.x - 90) * 180 / Math.PI - 90 }, time);
    c.parts.head.set({ y: -120 - 10 * c.loudness(time) }, time);
  },
});
```

```js
// talk.js
import { robot } from "./characters/robot/index.js";
const bot = robot(s, { x: 400, y: 700, height: 500 });
s.play(bot.send("dance", { style: "slow" }));    // an event with data of each kind
s.play(bot.costume("winter"));                   // a verb is an event with a fixed name
```

- **Events.** `bot.send(name, data)` sends an event to the character at the cursor. The character gets it in its handler, with the data and the time. A handler with `seconds` tells the script how long to wait when it plays the event. The verbs of an avatar are events with fixed names, and a character with no handler for a verb ignores it, thus a script works with each character.
- **Events from the speech.** A character gets `sentenceStart`, `sentenceEnd` and `word` with no work of the script.
- **The tick.** Limelight runs the tick for each frame at the end of the scene, in sequence, after the events of that time. The character keeps its values in `c.state`, thus it has behavior that no line of the script asked for. The tick writes values with `node.set(properties, time)`.
- **The context** `c` has the scene `s`, the `group`, the `parts`, the `state`, `random()`, `loudness(time)`, `speaking(time)` and `place(target, time)`, which gives the place of a node or of a point of the frame in the space of the character.
- **Assets.** A path in a file that the script imports is relative to that file, thus a package finds its own pictures.
- `examples/characters/mina` is a full package: a person from shapes with long hair that swings, arms with elbows that reach for a thing, and legs that walk when her group moves. `examples/character.js` uses her.
- **A wait of the live presentation.** The tick also runs for a loop of 8 seconds at each wait of the scene, and the live player shows that loop while it waits. Thus a character blinks and breathes while the presenter talks. The loop starts at the frame of the wait and ends at it, thus it has no jump. In the loop, the time of the presentation does not move: no event comes, and no sentence sounds. A timer of a character must use `c.clock`, which goes on through each wait, and not the time of the tick, which is only the time to write values at. The `waits` option of a character sets the length of the loop, and 0 gives no loop. `limelight frame talk.js --at <mark time> --held 3` writes a frame of a wait.
- The result of the tick is normal values in the timeline. Thus each render gives the same picture, and a bundle and the live player need no change.

A character uses functions that each script can use:

- `node.at(time)` gives the place of a node in the frame at a time, and `node.toLocal(x, y, time)` changes a point of the frame into a point of the space of a node.
- `s.bake((time, step, waiting) => { ... })` runs a function for each frame from the cursor to the end of the scene, when the scene ends. With `{ waits: 8 }` as its second argument, the function also runs for a loop of that length at each wait of the scene. `follower.set({ x: leader.at(time).x }, time)` in a bake makes one node follow a different node.
- `node.set(properties, time)` writes a value at a time. `s.at(time, body)` runs a body with the cursor at a time. `s.now` is the time of the cursor.
- `s.loudness(time)`, `s.mouth(time)` and `s.spoken()` give the loudness, the shape of the mouth and the sentences of the speech. The shape has `open` and `round`, each from 0 to 1.
- `s.voice(node, { height: [8, 60] })` makes a property follow the voice, `s.pulse(nodes, { height: 4 }, { every: [2, 6] })` makes a short change again and again, and `s.sprite(["a.png", "b.png"])` is a group of pictures that shows one of them.

## A scene in a scene

`s.embed(body, options)` plays a scene in a rectangle of a different scene, as a video does. Use it for a picture in a picture, and for a part that a script uses in more than one place.

```js
const demo = inner => {
  const box = inner.rect({ x: 300, y: 540, width: 300, height: 300, fill: "#b7f04a" });
  inner.play(box.to({ x: 1600, rotation: 180 }, 2));
};

scene("two views", s => {
  s.embed(demo, { x: 520, y: 540, width: 800, radius: 24, stroke: "#3fa7d6", background: "#0a0f1c" });
  s.embed(demo, { x: 1400, y: 540, width: 800, rotationY: -35, loop: true });
  s.wait(4);
});
```

- The body adds the nodes of the embedded scene. That scene has the size of the frame and its own time, which starts at zero.
- The embed node starts at the cursor and does not move it. It has the options of a video: `start`, `end`, `loop` and `ambient`. With no loop, its last frame stays.
- With no size, the node has the size of the frame. A `width` keeps the shape. The node has the options and the animations of an image: a radius, an outline, a shadow, an opacity, a rotation in 3D, an effect.
- With no `background`, the embedded scene is clear where no node draws.
- A wait for an input and an audio clip in the body have no effect. An embedded scene can hold an embedded scene.
- The check examines the text of an embedded scene. The limit for small text follows the size of the node: a text of 60 pixels in a node at a third of the frame shows at 20 pixels, which is too small.

## Particles

`s.particles(options)` adds many small parts that leave the position of the node. They start at the cursor.

```js
s.particles({ x: 960, y: 800 });                              // confetti that flies up and falls
s.particles({ kind: "sparks", x: 400, y: 500 });              // bright points in each direction
s.particles({ kind: "snow" });                                // flakes from the top of the frame, in a loop
s.particles({ x: 960, y: 540, count: 300, colors: ["#b7f04a"], spread: 360, gravity: 0, life: 1.5 });
```

- The kind gives a value to each option, and an option of the script replaces that value: `count`, `colors`, `shape` (`rect`, `circle` or `line`), `speedMin`, `speedMax`, `angle`, `spread`, `gravity`, `life`, `sizeMin`, `sizeMax`, `emit`, `sway`, `spin` and `seed`.
- `width` and `height` give the area in which the parts start. `loop: true` starts each part again at the end of its life.
- The place of each part is a function of the time and of the seed, thus each render gives the same picture, and the render on more than one core works.
- The parts continue to move while the live presentation waits at a mark. The live player does not go to a mark while the parts of a node with no loop show.
- A particles node is a node: it is in a group, it has an opacity, a blend mode and an effect, and an animation moves it.

## Effects

An effect is a shader that draws from the picture of a node, of a group or of a full scene.

```js
s.text("Limelight", { x: 960, y: 400, size: 200, bold: true, effect: "glow" });
const card = s.group({ x: 960, y: 700, effect: "glitch", effectValue: 0 });
s.play(card.to({ effect: 1 }, 0.3));               // the strength of the effect is a property
scene("old film", { effect: "grain" }, s => { /* ... */ });
```

- `glow` adds light around the bright parts, `gray` removes the color, `chromatic` moves the red part and the blue part away from each other, `glitch` makes rows jump to the side, and `grain` adds the grain of film.
- `effectValue` is the strength at the start, from 0 to 1. An animation changes it with the `effect` property.
- The effect of a group is for all its nodes as one picture. The effect of a scene is for its nodes and the background.
- An effect can be the shader code of the script. The shader reads the picture as `uniform shader content`, and it can read `iResolution`, `iTime` and `iValue` (the strength): `effect: "uniform shader content; half4 main(float2 p) { return content.eval(p).bgra; }"`.
- A node with an effect and a blend mode mixes the result of the effect with the picture below it.
- Skia draws `glow` and `gray` with its own functions, which are fast. `chromatic`, `glitch`, `grain` and the shader code of a script run a shader for each pixel, but only in the area around the node. The live player and the preview draw such a shader at half of the size in each direction, which is four times faster and a little less sharp. A shader effect on a full scene can still be too slow for the live player: run `limelight bench` before a live presentation. The MP4 has no such limit.

## More transitions, and a transition from a shader

There are eight more transitions: `slideUp`, `slideDown` and `slideRight` (the new scene pushes the old scene out), `iris` (a circle opens from the center), `blur` (the two scenes go out of focus), `pixelate` (the picture becomes large blocks), `glitch` (rows of the picture jump to the side) and `fadeBlack` (through black).

A transition can also be the code of a shader of the script. The shader reads the picture of the two scenes and the part of the transition that is complete:

```js
const melt = `
uniform shader from;
uniform shader to;
uniform float progress;
uniform float2 iResolution;

half4 main(float2 p) {
  float edge = progress * (iResolution.y + 200.0) - 100.0 * (1.0 + sin(p.x * 0.02));
  return p.y < edge ? to.eval(p) : from.eval(p);
}`;

scene("one", { transition: melt, transitionTime: 1 }, s => { /* ... */ });
```

- `from.eval(p)` and `to.eval(p)` give the color of a scene at a pixel. `progress` goes from 0 to 1, and `iResolution` is the size of the frame.
- Code that is not correct is an error when the script runs, with the message of the shader compiler.
- Skia draws the eight transitions with its own functions, which are fast. A transition from the shader code of a script draws the two scenes and then runs the shader for each pixel, thus it takes more time. The live player and the preview draw it at half of the size in each direction. Run `limelight bench` before a live presentation.

## Notes and the presenter view

```js
scene("intro", s => {
  s.note("Say who you are, and say that the talk has three parts.");
  s.play(title.to({ opacity: 1 }, 0.8));
  s.waitForInput();
  s.note("Give the three numbers.");
});
```

- `s.note(text)` starts a note for the presenter at the cursor. It does not move the cursor. The note shows until the subsequent note or the end of the scene, and `s.note("")` stops it.
- The audience does not see a note, and the MP4 does not hold it. A bundle holds the notes.
- `limelight present talk.js --presenter` opens the presenter view in a second window. The `P` key opens or closes it. A packaged player accepts the same argument and the same key.
- The presenter view shows the current frame, the note, a picture of the scene that follows, the time since the start, the time of day and the state of the playback, such as a wait at a mark.
- The `T` key sets the time since the start to zero.
- While the playback waits at a mark, the view shows the note from before the mark. A note that the script makes after `waitForInput()` shows after the presenter continues.
- With two displays, the presentation fills the display that is not the primary display, and the presenter view fills the primary display. With one display, the two windows have their usual size.
- `limelight frame talk.js --at 2 --presenter` writes the presenter view to a PNG. `limelight preview` also accepts `--presenter` and the `P` key.
- Each scene function of the library of parts accepts the option `presenterNote`, for example `listScene("why", "Why", items, { presenterNote: "Give an example." })`.
- `examples/hello.js` has three notes.

## Practice with target times

```js
presentation({ talkTime: 600 });                       // a talk of ten minutes
scene("intro", { target: 60 }, s => { /* ... */ });    // one minute for this scene
```

- `target` is the time in seconds that you plan to talk in a scene. `talkTime` is the time for the full talk: each scene with no target gets an equal part of the time that the scenes with a target do not use.
- The presenter view and the remote show the time in the current scene against its target, such as `1:15 of 1:00`, and how far you are behind the plan or ahead of it.
- When the live player closes, the terminal shows the time that you used in each scene against its target.
- The `T` key sets the clock and these times to zero, for a new practice.

## A record of a talk

```bash
limelight present talk.js --record        # writes talk.talk.json and talk.talk.wav
limelight render talk.js --talk talk.talk.json -o talk-recorded.mp4
```

- With `--record`, the live player writes the record of the talk when it closes: each action of the presenter with its time, and the microphone in a WAV file beside it. `--no-microphone` records only the actions.
- `render --talk` makes an MP4 of the talk. Limelight draws each frame again from the script and the actions, thus the MP4 has the full quality and is not a capture of the screen. The audio of the presentation continues at each wait, as it did in the talk, and the voice of the presenter is in the same audio stream.
- The record is a small JSON file. You can change the time of an action in it, or delete an action, and render again.
- A change of the script after the talk changes the MP4 of the talk. Keep the script that you presented.
- The operating system asks for permission to use the microphone at the first record. With no permission, the voice file has silence.
- The scene overview does not show in the MP4 of a talk. The picture waits while the overview was open.
- A packaged player accepts `--record` and `--no-microphone`. It writes the record beside the bundle file.

## A handout and chapters

- `limelight handout talk.js` writes `talk.pdf`: one picture for each scene and each wait, two on each page, with the title of the scene and the note of the presenter below each picture. `--paper a4` selects the paper, and `--no-notes` gives a handout for the audience.
- The MP4 from `render` holds one chapter for each scene, thus a video player shows a list of the scenes.
- `limelight chapters talk.js` prints one line for each scene with its start time and its title, such as `1:05 Why a script`. Put these lines into the description of a video on a video service.
- `scene("why", { title: "Why a script" }, ...)` gives a scene a title for a person. The scene functions of the library of parts give their title to the scene. With no title, the chapters and the handout show the name of the scene.

## A presentation for one viewer, with the answers as data

`limelight show talk.js` plays the presentation with no window. A web page shows the picture and has the buttons for back, next and each key of a choice. The command prints one line of JSON for each event, thus a program that made the presentation, such as an LLM, knows what the viewer did.

```
{"event":"ready","url":"http://192.168.1.20:8766/3f0c.../","page":"/path/talk.show.html","scenes":["intro","question"]}
{"event":"scene","index":1,"name":"question","line":12}
{"event":"answer","scene":"question","line":12,"key":"b","goes":"details","state":{}}
{"event":"done","answers":[{"scene":"question","line":12,"key":"b","goes":"details"}],"state":{}}
```

- The command writes a small page to `talk.show.html`, or to the file of `--page`. A chat that shows HTML can show that file. The small page looks for the computer at its own host and at each address of the computer, and it loads the page of the viewer from the server into a frame. Thus the same file works on that computer and on a phone on the same network.
- A browser can open the address of the `ready` line. It gets the page of the viewer directly.
- A choice mark is a question that selects the scene that follows: `s.choice({ a: "scene a", b: "scene b" })`. Show the meaning of each key in the scene.
- `s.ask(name, options)` is a question with a value as its answer. The page shows the controls below the picture, and the `answer` line has the name and the value:
  - `s.ask("parts", { prompt: "Which parts?", options: ["Rows", "Grid", "Table"], many: true })` gives a list of options. With no `many`, the viewer selects one option.
  - `s.ask("sure", { scale: 5 })` gives a number from 1 to 5.
  - `s.ask("why", { text: true })` gives a text of 500 characters or less.
  - `s.ask("plan", { html: '<label>Days <input name="days" type="number" required></label>' })` is a form of the script. The page shows the HTML, and the answer is an object with the value of each control that has a name: a number for a number field and a range, true or false for one check box, a list for check boxes with the same name, and a text for each other control. A required control stops the send until it has a value. A script and an event attribute in the HTML have no effect.
  - The viewer can go on with no answer. In the window player and in the MP4, a question is a wait for an input.
- The viewer can write a question at any moment. It is a `question` line with the scene, the line of the script, the seconds in the scene and the text.
- **A presentation that grows.** Put `more();` at the end of the script. The viewer who comes to the end then sees that the next scene is not ready, and the output gets a `waiting` line. Add scenes to the script file while the command runs. The command runs the script again, keeps the viewer in the same scene, and prints a `reloaded` line. A viewer who waited at the end goes into the new scene. For a viewer who waits at a different place, the page shows a notice with the count of the new scenes and a button that goes to the first of them. Thus put the scenes that answer a question of the viewer before the scene of the viewer: the viewer then comes back to that scene after them. A script with an error gives an `error` line, and the presentation does not change. Remove `more();` with the last scene.
- The MCP server has the same functions as tools, for an LLM with no shell: `show` plays a script and returns the page for the chat, `show_events` waits for the next event of the viewer, and `show_stop` stops the show.
- `limelight events <address> --after <count>` waits for the next event of the viewer and prints it, with `{"next": <count>}` as its last line. A program runs it again with that count after each change of the script. The address is the `url` of the `ready` line.
- The command ends when the viewer pushes Done, or after `--timeout` minutes (30 by default) with a `timeout` line.
- The playback starts when the first page asks for it. The page asks for the next picture after it drew the picture before, at 30 pictures each second at most, thus no picture waits in the network.
- A presentation with audio has sound in the page. It starts with two buttons, "Start with sound" and "Start with no sound", because a browser plays sound only after an action of the person. The server sends the mix of the voice, the music and the sounds as samples, and the page plays them in step with the picture.
- Each address has a random code. A page from a different address can use the server, because a chat shows a page in a frame with no origin, thus the code is the only key. Do not give the address to other persons.

## A thumbnail

A thumbnail is one picture that stands for the presentation. The script makes it, thus it has the colors, the fonts and the functions of the scenes.

```js
thumbnail(s => {
  s.text("THIS VIDEO", { x: 84, y: 255, size: 159, bold: true, align: "left" });
  s.text("IS A SCRIPT", { x: 84, y: 435, size: 159, bold: true, align: "left", fill: "#b7f04a" });
});
```

- The body gets the same object as the body of a scene. The picture is the state at the end of the body.
- `thumbnail({ scene: "intro", at: 2 })` makes one frame of a scene the thumbnail. `thumbnail("cover.png")` uses a picture file, which covers the frame.
- The thumbnail is not a scene. It adds no time to the MP4, and it has no chapter.
- `thumbnail(s => { ... }, { video: 2 })` starts the MP4 with the thumbnail for 2 seconds. The scenes, the captions, the chapters and the audio start after it. A thumbnail from a scene has the option in its one argument: `thumbnail({ scene: "intro", video: 2 })`.
- `limelight render talk.js` puts the thumbnail into the MP4 as its cover, which a file manager and a media program show. It also writes `talk.png` beside the MP4, because a video service does not read the cover: upload that file as the thumbnail of the video.
- `limelight thumbnail talk.js` writes only the PNG. The PNG of a wide frame is 1280 pixels wide.
- `limelight present talk.js` and the player show the thumbnail first. Space, a click or the remote starts the first scene. `--no-thumbnail` starts with the first scene. The record of a talk keeps the thumbnail: its MP4 shows the thumbnail for the time that the audience saw it.
- In the preview, the N key shows or hides the thumbnail.
- The handout has the thumbnail as its cover page, and the review sheet has it as its first picture.
- The check examines the text of the thumbnail. A viewer sees a thumbnail at a small size, thus the smallest text is 48 pixels at 1080 pixels of height, which is two times the limit of a scene.
- An MP4 with a cover holds its manifest in the comment tag. An MP4 with no cover holds it in the tag with the name `limelight`.
- `examples/promo.js` has a thumbnail.

## A phone as the remote

`limelight present talk.js --remote` makes a phone the remote of the presentation. A packaged player accepts the same argument.

- The window shows a QR code. Scan it with a phone on the same network. The page shows the current frame, the note, the time since the start, the time of day and the state of the playback.
- The page has a Next button and a Back button, a list of the scenes to go to one, a button for each key of a choice mark, and a button that sets the clock to zero.
- The `Q` key shows or hides the code. The code also goes away after the first command from the phone.
- The phone thus replaces a second display: the audience sees the presentation, and the presenter reads the notes on the phone.

What the option opens on the computer:

- A web server on port 8765 of the computer, or on a different port if a program uses that one. A device on the same network can connect to it. The operating system can ask if it must permit that.
- Each address has a random code of 12 characters, which is new at each start. A request with no code gets no content.
- A command can only continue, go back, go to a scene, select a choice, and set the clock to zero. The server reads no file and writes no file.
- The connection has no encryption. A person on the same network who sees the address can read the notes and control the presentation. Do not use the option on a network that you do not trust.

## The scene overview

The `Tab` key in the live player and in the preview shows all scenes as small pictures with their numbers and their names. The playback stops while the overview shows.

- The arrow keys select a scene. `Enter`, `Space` or a click goes to the start of the selected scene. In the live player, the playback starts there.
- `Tab` or `Escape` closes the overview, and the playback continues from where it was.
- `Shift+Tab` shows the overview only in the presenter view, and the audience continues to see the current frame. A click in the presenter view also selects a scene. With no presenter view, `Shift+Tab` does the same as `Tab`.
- The picture of a scene is its frame at its first wait, because a scene builds its content up to that wait.
- `limelight frame talk.js --overview` writes the overview to a PNG.

## A first script from an outline

`limelight outline talk.md` reads a Markdown outline and writes `talk.js`, a script that uses the library of parts. The author or an LLM then changes the script.

- A heading of the first level becomes a title scene. The paragraph below it is the line below the title.
- Each other heading starts a section. In a section, a list becomes a list scene, a code block becomes a code scene, and an image becomes an image scene.
- A paragraph beside a code block or an image becomes its note. A section with only paragraphs becomes a list scene, and a heading with no content becomes a title scene.
- A comment, `<!-- text -->`, becomes a note for the presenter in the scene of its section.
- A table becomes a table scene. A table with more than six rows continues in a second scene with the same header.
- A list with more than six points continues in a second scene.
- A text that has no place in a scene stays in the script as a comment, and the command prints the number of those texts.
- The command runs the check on the script that it wrote and prints the result.
- The command does not replace a script that exists. `--force` permits that, and `-o` gives a different name.
- `examples/outline.md` is an outline, and `examples/outline.js` is the script from it.

## Captions

- The MP4 holds the captions as a subtitle stream, which a video player can show or hide.
- `render --captions` draws the captions into the picture, for a service that does not show a subtitle stream. That MP4 has no subtitle stream, because a player would then show each caption two times.
- In the preview and in the live player, the C key shows or hides the captions. `--captions` shows them from the start.
- `limelight captions deck.js -o deck.srt` writes an SRT file. With a `.vtt` name, it writes a WebVTT file. A video service accepts these files.
- `frame --captions` and `sheet --captions` show the captions, thus an LLM can check them.

## The declarations of the script API

`limelight types -o limelight.d.ts` writes the TypeScript declarations of the script API. An editor uses the file for completion, and an LLM reads it to learn each function and each option.

## One video for each language

```js
presentation({ languages: ["en", "de"], voices: { de: "Anna" } });

scene("intro", s => {
  s.text(tr({ en: "Hello", de: "Hallo" }), { x: 960, y: 540 });
  s.say(tr({ en: "This is the first sentence.", de: "Das ist der erste Satz." }));
});
```

```bash
limelight render talk.js --language all     # writes talk-en.mp4 and talk-de.mp4
limelight review talk.js --language de
```

- `languages` gives the languages of the presentation. `tr({ en, de })` gives the text of the language of the run, and `language` is the code of that language.
- `--language de` selects a language for each command with a script. With no option, the language is the first one.
- The script runs one time for each language. The speech of each language sets its own timing, thus each MP4 has its own duration, its own captions and the correct language of its subtitle stream.
- `voices` gives each language its own voice. A language with no voice there has the voice of the `voice` option.
- If `tr` has no text in the language, the result is the text of the first language. The `review` command lists those texts with their lines.
- A cue in a sentence can have a different word in each language: `{box}` in English and `{box|Kasten}` in German start the same function.
- `examples/languages.js` is a scene in English and German with two Piper voices.

## Other frame shapes

```bash
limelight render talk.js --size tall      # 1080 x 1920, writes talk-1080x1920.mp4
limelight check talk.js --size square     # 1080 x 1080
limelight preview talk.js --size 1280x720
```

- `--size` replaces the frame size of the script. Each command with a script accepts it. The names are `wide` (1920 x 1080), `tall` (1080 x 1920) and `square` (1080 x 1080).
- One script thus gives a wide video and a tall video, if it finds its positions from the size of the frame: `s.width`, `s.height` and the layout containers.
- The scenes of the library of parts fit a wide frame, a tall frame and a square frame. In a tall frame, a note is below the code or the image, a diagram has two columns, and a long line of code goes on to a new line.
- A script with fixed pixel positions does not fit a different shape. Run `check` with the size: it finds each text that is outside the frame.
- The sizes of the library of parts are for a frame whose shorter side is 1080 pixels.

## A script in TypeScript

A script can be a `.ts` file. Each command accepts it in place of a `.js` file, and a script can import a `.ts` file, with or with no extension in the import.

- Limelight removes the types before it runs the script. It does not check the types. An editor does that check: write `limelight types -o limelight.d.ts` into the folder of the script.
- A fault gives the line of the TypeScript file.
- The TypeScript compiler does the work. It is a JavaScript program, and Limelight runs it inside a script engine of its own. On the first `.ts` script, Limelight downloads the compiler from the npm registry, about 4 MB, makes sure that its hash is correct, and keeps it in a cache. A script in JavaScript needs no download.
- The first run of a changed script needs about one second more. The result goes into a cache.
- `examples/typed.ts` is a scene in TypeScript.

## A guide and tools for an LLM

- `limelight guide` prints how to write a script: the procedure, the rules for a good result, what each finding of the review means, and the usual faults. Give it to an LLM before it writes a script.
- `limelight mcp` runs a Model Context Protocol server on the standard input and output. An LLM then uses these commands as tools: `guide`, `types`, `review`, `check`, `diff`, `frame`, `inspect`, `outline`, `render`, `show`, `show_events` and `show_stop`. The `review`, `diff` and `frame` tools give their picture in the result, thus the LLM sees it with no file.
- `.mcp.json` in this repository starts that server for Claude Code. It needs `dotnet build` first. For a different client, use the command `limelight mcp`.

## Limelight in a different project

An LLM in a different project needs three things: the command, the tools, and one text that tells it to start with the guide. All that it must know after that comes from Limelight itself, through `limelight guide` and the descriptions of the tools. It needs no file of this repository.

1. Run `scripts/install.sh` on macOS and Linux, or `scripts\install.ps1` in PowerShell on Windows. It publishes the command-line program to `~/.local/share/limelight` and writes the command `~/.local/bin/limelight` (`limelight.cmd` on Windows). The computer needs a copy of this repository and the .NET 10 SDK. It needs no ffmpeg: the command-line program downloads its own, as the next part tells. Run the script again after a change to Limelight.
2. Give the tools to Claude Code for each project of the user: `claude mcp add --scope user limelight -- ~/.local/bin/limelight mcp`. For one project, put the same command into its `.mcp.json`. A different client starts `limelight mcp` as an MCP server on the standard input and output.
3. Run `limelight agents`, and put its text into the `CLAUDE.md` or the `AGENTS.md` of the project, or into the file of the user for all projects. An LLM with the MCP server connected gets the same pointer from the instructions of the server.

The `package` command still needs this repository, because it builds the player program.

### The ffmpeg that Limelight uses

The command-line program downloads ffmpeg on its first use: version 8.1.3-2 of the jellyfin-ffmpeg project on GitHub, for macOS, Windows and Linux, each for Intel and ARM64. The download is 31 to 65 MB. The version and the SHA-256 hash of each archive are fixed in the code, thus each computer has the same ffmpeg, and Limelight refuses a file with a different hash. That build has the GPL license and the x264 encoder. Limelight runs it as a separate program and does not link it.

- `LIMELIGHT_FFMPEG=system` uses the ffmpeg on the PATH.
- `LIMELIGHT_FFMPEG=<folder>` uses the `ffmpeg` and the `ffprobe` of that folder.
- A computer with no network, or a platform with no build, uses the ffmpeg on the PATH.
- The player needs no ffmpeg and downloads none.

**Caution: the install on Windows has no test yet.** The code of Limelight has no part that is only for macOS, and the speech program, the video decoder and the window library each have a Windows version. But no person ran Limelight or `install.ps1` on Windows.

## How an LLM examines its work

These commands need no window, and each one runs the script again.

1. Run `review` for one report of the full presentation: each scene with its line, its duration, its marks and its notes, the pace, and the result of the check. It also writes a PNG with one frame for each scene and each wait. The pace part finds a scene that shows more words than an audience can read in its time, and a scene that is very short.
2. Run `check` for only the layout faults. It finds layout faults with no picture: text outside the frame, text that covers other text, text that is wider than the box below it, small text, low contrast, a caption that shows for too short a time, and a caption that covers a text. Each finding has the scene, the time span, the node and the line of the script that made the node. The exit code is 1 if there is a finding.
3. Run `inspect` to read the scenes, the marks and the duration.
4. Run `sheet` and look at the PNG. `--columns` and `--cell` set the layout of the sheet. `--live` shows the frames as the live player shows them. It shows frames from the full timeline and the frame at each mark, with the time and the scene below each frame.
5. Run `frame --at` to look at one time at full size.
6. Run `inspect --at` to read the position, the opacity, the scale and the rotation of each node at one time, with the line of the script that made the node.
7. Run `diff` after a change. It compares the script with the last git commit, or with `--base <commit or script file>`, and prints the scenes that changed with their lines. It compares the frames at times from the start of each scene, thus a scene that only moved in time has no change. `-o diff.png` writes the old frame and the new frame of each scene that changed.

A script error goes to the error output with exit code 1. The message gives the line of the script.

The line of a node is the line of the script whose code made it. For a node from the library of parts, that is the line of the call of the scene function. For a node from a file that the script imports, the result also gives the file and the line there. In the preview, a click on a node prints its line.

## License

Limelight has the MIT license. See `LICENSE`. `THIRD-PARTY-NOTICES.md` lists the licenses of the other parts that Limelight uses.
