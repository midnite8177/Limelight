# How to write a Limelight script

Limelight makes a presentation from one JavaScript file. The script runs one time and records a timeline. One timeline gives a linear MP4 and a live presentation that waits for the presenter.

## The procedure

1. Write an outline in Markdown, then run `limelight outline talk.md`. Or write the script directly.
2. Run `limelight review talk.js -o review.png`. Read the text, and look at the PNG.
3. Correct each fault. A fault gives the line of the script.
4. After each change, run `limelight diff talk.js -o diff.png`. It shows the scenes that changed since the last git commit. Make sure that only the scenes that you changed are different.
5. To look at one moment, run `limelight frame talk.js --at 12.5 -o frame.png`. To read the values of each node, run `limelight inspect talk.js --at 12.5`.
6. Run `limelight render talk.js` for the MP4, or `limelight present talk.js` for the live presentation.

`limelight types` prints each function and each option of the script API. Read it before you use a function that this guide does not show.

## A script

```js
import { start, titleScene, listScene, codeScene, imageScene, diagramScene, chartScene, heading, theme } from "limelight/parts";

start();                                  // 1920 x 1080, 30 frames for each second, the theme background
titleScene("title", "Limelight", "Presentations from a script.");
listScene("why", "Why a script", ["A script is text.", "One file gives two outputs."]);

scene("custom", s => {                    // a scene with your own nodes
  heading(s, "A custom scene");
  let box, label;
  s.row({ x: s.width / 2, y: s.height / 2, gap: 60 }, row => {
    box = row.rect({ width: 300, height: 200, radius: 24, fill: theme.second, opacity: 0 });
    label = row.text("The layout finds the positions.", { size: 46, width: 600, align: "left", opacity: 0 });
  });
  s.play(box.to({ opacity: 1 }, 0.5));    // play moves the cursor by the duration
  s.play(label.to({ opacity: 1 }, 0.5));
  s.wait(2);                              // time for the audience to read
  s.waitForInput();                       // the live presentation waits here; the MP4 does not
});
```

## Rules for a good result

- **One idea in one scene.** A scene with more than 40 words on the screen is too full. Divide it.
- **Use the library of parts first.** `titleScene`, `listScene`, `codeScene`, `imageScene`, `tableScene`, `diagramScene` and `chartScene` each make a full scene with a correct layout. Write your own nodes only when no part fits.
- **Find positions from `s.width` and `s.height`**, not from fixed numbers, for a script that must also give a tall video. Then run `limelight check talk.js --size tall`.
- **Use `row`, `column` and `grid` for positions.** Do not calculate pixel positions for nodes that are side by side. A container finds the positions from the sizes of its content.
- **Give a text a `width`** if it can be long. The text then goes on to a new line, and it does not leave the frame.
- **Use `**bold**`, `` `code` `` and `[words](#b7f04a)` in a text** for the one word or the two words that matter. Do not make a full line bold.
- **Keep text large.** At 1080 pixels of height, 46 is a good size for body text, and 24 is the smallest size that the check accepts.
- **Build a scene in steps.** Make a node with `opacity: 0`, then `s.play(node.to({ opacity: 1 }, 0.4))`. `s.stagger(0.5, a, b, c)` starts animations one after the other.
- **Bring a title in by its letters or its words.** `const title = s.split("Limelight", { size: 200 }); s.play(title.in({ y: 80, opacity: 0 }, { each: 0.05 }))`. Use `by: "word"` for a line of text. Do not use it for body text: many parts that move take the attention away from the content.
- **Use `node.from({ y: 1200, opacity: 0 }, 0.6)` for a node that comes in.** Make the node at its end place. It needs no `opacity: 0` and no second set of values.
- **Use `presentation({ motionBlur: true })` for a video with fast moves.** The MP4 then looks smooth. The preview does not show the blur, thus look at a frame with `limelight frame`.
- **Use `"spring"` or `"easeOutBack"` for a thing that comes in**, such as `box.to({ scale: 1 }, 0.6, "spring")` from `scale: 0`. Use the default easing for a move from one place to a different place.
- **Give the audience time.** The MP4 does not wait at a mark. After the content of a scene is complete, add `s.wait(seconds)` with about one second for each three words on the screen. The live presentation and the preview do not play that wait: they go to the mark as soon as the picture is still.
- **End each scene with `s.waitForInput()`.** A presenter then controls the pace of the live presentation.
- **Use `s.say(sentence, () => { ... })` for a narrated video.** The speech sets the timing, the sentence shows as a caption, and the animations in the body run while the sentence sounds. Write short sentences.
- **Do not change a sentence without a reason** in a script with `speech: "recorded"`. The author recorded each sentence, and a changed sentence has no recording until the author records it again.
- **For a video in more than one language**, give the languages in `presentation({ languages: ["en", "de"] })` and write each text as `tr({ en: "...", de: "..." })`. Then run `limelight review talk.js --language de` for each language: it lists each text with no translation.
- **Add music with `s.audio("music.m4a", { loop: true, volume: 0.4 })`.** The music goes down while a sentence sounds, thus you do not set a low volume for the full video.
- **Show a thing when the voice names it.** A cue in braces starts a function at that word: `s.say("First the {box} comes in, then the {arrow}.", { box: () => s.play(show(box)), arrow: () => s.play(show(arrow)) })`. This is better than `s.stagger` with a time that you estimate.
- **Use `s.background(() => { ... })` for two things at the same time.** `s.play`, `s.say` and `s.terminal` each move the cursor to their end. A background body does not move the cursor, thus the voice speaks while a terminal types, or a group turns while its content changes.
- **Use `s.note(text)` for the presenter.** The audience does not see a note.
- **A node belongs to its scene.** A scene starts empty. To show the same thing in two scenes, make it in each scene, or write a function that makes it.
- **Keep a thing on the screen between two scenes with an `id`.** Give the node the same `id` in the two scenes. The node of the new scene then moves from the old place to its own place. Use it when a title becomes a heading, or when a part of a diagram becomes the subject of the next scene.
- **Change the `layer` to put a node above or behind a different node.** The sequence of the script is the default. `s.play(card.to({ layer: 1 }, 0))` brings the card to the front at that moment. Move the node away from the others first, or the change shows as a jump.
- **Make a thumbnail with `thumbnail(s => { ... })`** for a video that goes to a video service. Use five words or less in a very large size, one picture or one block of code, and strong contrast. Keep the bottom right corner free, because a video service puts the duration there. Run `limelight thumbnail talk.js -o thumbnail.png` and look at the PNG.
- **Use one transition for the full presentation**, such as `presentation({ transition: "dissolve" })`. Many different transitions take the attention away from the content.
- **Put an avatar into a narrated video with `avatar(s, options)`** from the library of parts, before the first `s.say` of the scene. Use its `lookAt(node)` and `pointAt(node)` functions in the cues of a sentence, thus the character looks at the thing that the voice names. Use one avatar, and keep it at one side of the frame.
- **Use `s.embed(body, options)` to show a small scene in a frame**, for example a demo beside its explanation. Write the body as a function, and use it in each scene that needs it.
- **Use `s.particles()` for one moment that is a success or an end**, not in each scene.
- **Use an `effect` for one thing that must get the attention**, such as `effect: "glow"` on a title. An effect on each node makes the picture restless and the live player slow.
- **Use a group with a `clip` to show a thing from behind an edge**, and `blend: "add"` for light. Do not use the two for normal content.
- **Play an animation from a designer with `s.lottie("file.json")`.** Do not write a Lottie file yourself: use nodes and animations for that.
- **Show mathematics with ``s.formula(String.raw`...`)``**, not with text. A formula is an image node, thus it goes into a `row` or a `column`.
- **Show commands with `s.terminal(steps)`**, not with a picture of a terminal. A text that starts with `"$ "` is a command that the terminal types, and each other text is its output.
- **Use a video clip that is longer than its scene.** A clip with `loop: true` starts again at its end, and the audience sees a jump if the last frame and the first frame are different. Run `limelight review` and compare the duration of the scene with the duration of the clip.
- **Use `s.shader(code)` only for a background or a decoration**, not for content. Write a smooth shader, and run `limelight bench` to make sure that it has no late frame.
- **Use `limelight show talk.js` to show a thing to one person and get an answer.** Write short scenes with no speech, one idea in each, and end each scene with `s.waitForInput()`. Ask with `s.ask("name", { options: [...] })`, `{ scale: 5 }` or `{ text: true }`. For a different control or more than one value, write a form: `{ html: '<label>Days <input name="days" type="range" min="1" max="30"></label>' }`, with a `label` around each control and a `name` on each control. Ask one thing in each scene, and show the question in the scene also. Do not make a presentation for a question that one sentence can ask.
- **Show the page of a show in the chat.** The `show` tool and the `ready` line of `limelight show` give a small page as `html`. Show that page to the person exactly as it is, in a chat that shows HTML. Then wait with `show_events`, or with `limelight events <address>`. A script with speech or music has sound in the page.
- **Let a presentation for one person grow.** End the script with `more();`, start `limelight show`, then run `limelight events <address>` to wait for an answer or a question of the viewer. Add as many scenes as the answer needs. Put them before the scene of the viewer if that scene has an open question, and after it if not. Keep the names of the scenes that exist, and run `limelight check` on a copy before you write the script file. Remove `more();` with the last scene.
- **Colors are hex values**, such as `"#3fa7d6"`. The theme has `theme.accent`, `theme.second`, `theme.text` and `theme.dim`.
- **A path of an asset is relative to the script.**

## What the review finds, and what to do

| Finding | What to do |
| --- | --- |
| `outside`: a text is outside the frame | Give the text a `width`, make it smaller, or move it. |
| `overlap`: two texts cover each other | Put them in a `column` or a `row`, or move one of them. |
| `overflow`: a text is wider than the box below it | Make the box wider, or give the text a `width` that is less than the box. |
| `cut`: the clip of a group cuts a text | Make the clip larger, or move the text into the shape. |
| `small`: a text is too small | Use a size of 24 or more at 1080 pixels of height. |
| `contrast`: a text has low contrast | Use `theme.text` on a dark fill, or change the fill. |
| `caption`: a caption shows for too short a time | Make the sentence shorter, or give the caption more time. |
| `caption-overlap`: a caption covers a text | Move the text up. A caption is at the bottom of the frame. |
| Pace: too many words for the time | Add `s.wait`, or divide the scene. |

## Faults that occur frequently

- A node is not visible, because its `opacity` is 0 and no animation changes it. Run `inspect --at` and read its opacity.
- An animation does not run, because the script made it and did not give it to `s.play`.
- All animations run at the same time, because they are in one `s.play` call. Use one call for each step.
- A scene is very short, because it has no `s.wait`.
- The script stops with an error. The message gives the line. Correct that line first, because the script records nothing after an error.
