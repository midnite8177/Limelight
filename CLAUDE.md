# Project Instructions for AI Agents

This file provides instructions and context for AI coding agents working on this project.

<!-- BEGIN BEADS INTEGRATION v:1 profile:minimal hash:6cd5cc61 -->
## Beads Issue Tracker

This project uses **bd (beads)** for issue tracking. Run `bd prime` to see full workflow context and commands.

### Quick Reference

```bash
bd ready              # Find available work
bd show <id>          # View issue details
bd update <id> --claim  # Claim work
bd close <id>         # Complete work
```

### Rules

- Use `bd` for ALL task tracking — do NOT use TodoWrite, TaskCreate, or markdown TODO lists
- Run `bd prime` for detailed command reference and session close protocol
- Use `bd remember` for persistent knowledge — do NOT use MEMORY.md files

**Architecture in one line:** issues live in a local Dolt DB; sync uses `refs/dolt/data` on your git remote; `.beads/issues.jsonl` is a passive export. See https://github.com/gastownhall/beads/blob/main/docs/SYNC_CONCEPTS.md for details and anti-patterns.

## Agent Context Profiles

The managed Beads block is task-tracking guidance, not permission to override repository, user, or orchestrator instructions.

- **Conservative (default)**: Use `bd` for task tracking. Do not run git commits, git pushes, or Dolt remote sync unless explicitly asked. At handoff, report changed files, validation, and suggested next commands.
- **Minimal**: Keep tool instruction files as pointers to `bd prime`; use the same conservative git policy unless active instructions say otherwise.
- **Team-maintainer**: Only when the repository explicitly opts in, agents may close beads, run quality gates, commit, and push as part of session close. A current "do not commit" or "do not push" instruction still wins.

## Session Completion

This protocol applies when ending a Beads implementation workflow. It is subordinate to explicit user, repository, and orchestrator instructions.

1. **File issues for remaining work** - Create beads for anything that needs follow-up
2. **Run quality gates** (if code changed) - Tests, linters, builds
3. **Update issue status** - Close finished work, update in-progress items
4. **Handle git/sync by active profile**:
   ```bash
   # Conservative/minimal/default: report status and proposed commands; wait for approval.
   git status

   # Team-maintainer opt-in only, unless current instructions forbid it:
   git pull --rebase
   git push
   git status
   ```
5. **Hand off** - Summarize changes, validation, issue status, and any blocked sync/commit/push step

**Critical rules:**
- Explicit user or orchestrator instructions override this Beads block.
- Do not commit or push without clear authority from the active profile or the current user request.
- If a required sync or push is blocked, stop and report the exact command and error.
<!-- END BEADS INTEGRATION -->

## Git

This section overrides the Beads block above and the `bd prime` output.

- Commit the work. Source code, tests, examples, docs, `GLOSSARY.md` and ADRs go into git after each finished task. Do not ask first.
- The lines "no git operations" and "stealth mode" in the `bd prime` output apply only to the beads database and the files in `.beads/`. They do not apply to the work.
- Do not add `.beads/` to git, and do not run a Dolt remote sync.
- Push only when the user asks.



## Traps

- Do not publish the player with `EnableCompressionInSingleFile`. On osx-arm64 with .NET 10, a compressed single-file program fails with an access violation in about 30 of 100 starts when it uses `Parallel.For`.
- After a change to the player, to the package command or to a decoder, run `scripts/stress-player.sh <player program>`. A failure that occurs in 4 of 100 starts does not show in one manual run.
- `bench <script>` and the window give the true draw time. To check the window code for a pause, run `present <source>` with the dummy SDL drivers and look for `Late frame` lines. A check of single frames does not show a pause.
- Before you write or change an example script or a script for the user, read `src/Limelight.Core/guide.md`. It has the rules for a good result. A new rule from that work goes into that file, and a test runs the script in it.
- To examine a script, run `limelight review <script> -o out/review.png` and read the text and the PNG. It gives each scene with its line, the pace and the check result in one command.
- After a change to a script, run `limelight diff <script> -o out/diff.png` and read the PNG. It shows the scenes that changed since the last commit, thus you see the effect of the change and each effect that you did not intend.
- After a change to an example script, run `limelight check` on it. A test runs the check on each example, and a finding fails that test.
- Run `scripts/verify.sh` before each commit, and commit only if its exit code is zero. Join the two with `&&` in one command: `scripts/verify.sh && git commit`. With `;` between them, the commit goes in after a failed test. A pipe of `dotnet test` into `grep` hides a failed test. A new test that starts a process must pass in `scripts/verify.sh 10`, because a fault in the timing of a process shows only in some runs.
- Do not capture the screen of the user. Use `SDL_VIDEODRIVER=dummy SDL_AUDIODRIVER=dummy` to run a window program with no window and no sound.

## Build & Test

```bash
dotnet build
dotnet test
dotnet run --project src/Limelight.Cli -- <command> <source>
```

The tests need `ffmpeg` and `ffprobe` on PATH.

## Architecture Overview

- `src/Limelight.Core` holds all the logic. `ScriptHost` runs a script one time and records a `Timeline`. `FrameRenderer` draws a frame from a timeline and a time. `AudioMixer` mixes the audio clips. `VideoEncoder` writes the MP4. `Bundle` writes and reads the data for the live player. `Checker` finds layout faults with no picture.
- Each node kind is one class in `NodeTypes.cs`: its properties, the box of its content, and its draw code. A new node kind is a new class there, a call in `ScriptHost`, and its options in `limelight.d.ts`.
- `src/Limelight.Preview` holds the SDL3 window for the preview and the live player. `PreviewSession` in Core holds its logic, with no window.
- `Outline` in Core writes a first script from a Markdown file. It only calls scene functions of `parts.js`, thus a new kind of scene is a function there first.
- `Piper` in Core is the speech engine "piper". It downloads the sherpa-onnx speech program and a voice, and runs the program as a separate process. Do not link that program or its library into Limelight: it holds espeak-ng, which has the GPL license.
- An embed node holds a timeline with one scene (`Node.Inner`), and each `FrameRenderer` has one more renderer for each embed node. The thumbnail has the same form: a timeline of its own. Code that goes through `Timeline.Scenes` does not see these scenes.
- An effect and a shader transition draw the nodes into a picture, then a shader draws the frame. `FrameRenderer` changes its canvas for that time, thus draw code must use the canvas of the host and must not keep a canvas.
- A character is JavaScript in `parts.js` (`character()`): it records the events of the script and runs the tick of the character in a bake. A bake (`SceneRecorder.Bake`) runs when its scene ends, for each frame, because only then each animation of the scene is known. `NodeHandle.At` gives the place of a node at a time, and `NodeHandle.Set` writes a value at a time.
- A wait loop is in the tracks of the nodes, at times after the end of each presentation (`WaitLoop.FirstBase`). The session gives the renderer the mark and the seconds of a wait (`PreviewSession.Wait`, `FrameRenderer.Wait`), and the renderer then reads the tracks at the time of the loop. A node type must use `Shape.MediaTime` for a video, an animation and a shader, and `Shape.Time` only for the values of tracks.
- The mouth of an avatar from pictures follows the voice through `SceneRecorder.Voice`: each `say()` call measures the loudness of its audio in each frame (`SpeechLevels`) and writes segments to the tracks that follow it. A pulse writes its segments at the end of its scene, because only then the scene has its duration.
- A Lottie node plays a Lottie file with the Skottie module of SkiaSharp. Each `FrameRenderer` has its own animation object, because a seek changes its state.
- `Kokoro` in Core is the speech engine "kokoro". It runs the same speech program as `Piper` with a different model, thus it uses the download code and the process code of `Piper`.
- The thumbnail of a presentation is `Timeline.Thumbnail`: a timeline of its own with one scene, a time in a scene of the presentation, or a picture file from a bundle. `Thumbnails` in Core draws it. It is not in `Timeline.Scenes`, thus code that goes through the scenes does not see it. `PreviewSession.Poster` is true while the live presentation shows it.
- `PresenterView` in Core draws the presenter view with no window. `frame <source> --at <seconds> --presenter` writes it to a PNG, which is the way to look at it with no screen. `PresenterWindow` in Preview shows it. `SceneOverview` in Core draws the scene overview, and `frame <source> --overview` writes it to a PNG.
- A node and a scene have the line of the script that made them (`Node.Line`, `Scene.Line`), from the call stack of the script engine. A new result for an author or an LLM must give that line.
- The state of a live presentation is in `PreviewSession`, which does the changes of the state marks and the tests of the jumps. The script runs one time and does not know the state. The renderer gets the state from the session for each frame (`FrameRenderer.State`).
- `Talk` in Core plays the record of a talk again with no window. The window and the replay do each action of the presenter through `Talk.Apply`, thus an action has the same effect in the two. A new key of the presenter must go through that function, or the MP4 of a talk does not have it.
- `RemoteServer` in Core is the web server for a phone as the remote. Only the window thread uses the session: it gives the server the state and takes the commands from a queue. A new command must not read or write a file.
- `Formula` in Core changes LaTeX text to an SVG file with the MathJax library, which it downloads and runs inside a script engine, as `TypeScript` does with its compiler. The SVG then goes the way of each SVG image.
- `TypeScript` in Core changes a `.ts` script to JavaScript with the TypeScript compiler, which it downloads and runs inside a script engine. The line of each result goes through the line map (`ScriptHost.MapLine`), thus a new place that reads a line of the script engine must use that map.
- The draw sequence of a scene is by the layer of each node, then by the sequence of the script. `Geometry.ByLayer` gives it to the renderer, and `Geometry.DrawSequence` gives it to the check and to the node picker. A new place that must know which node is above a different node must use it, not the index of the node.
- `ParallelFrames` in Core draws the frames of a render on more than one core, each with its own `FrameRenderer`. Draw code must thus keep no state that two renderers share. A test compares the frames of one renderer with the frames of many.
- `src/Limelight.Svg` changes an SVG file into a PNG at record time. Only the command-line program and the tests refer to it, through `ScriptHost.SvgImages`, thus the player does not get the SVG library. A new format that only the record of a script needs goes the same way.
- `src/Limelight.Cli` holds the commands. `src/Limelight.Player` is the program in a package.
- A change that must not change the picture must pass `scripts/compare-frames.sh`, which compares frames of each example with a commit.

## Conventions & Patterns

_Add your project-specific conventions here_
