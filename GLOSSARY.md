# Glossary

- **Presentation.** The full work that one script describes.
- **Script.** The JavaScript file that describes a presentation. It runs one time, and it records a timeline.
- **Timeline.** The record of a presentation: its scenes, nodes, animations and marks. A frame is a function of the timeline and a time.
- **Scene.** A named part of the timeline with a start time and an end time. Scenes follow each other. Avoid: slide.
- **Node.** One thing that a scene draws: text, a rectangle, an ellipse, an image or a video. Avoid: element, layer, sprite.
- **Asset.** A media file that a script names with a path relative to the script. Avoid: resource.
- **Source part.** The part of an asset, between a start and an end, that a video node or an audio clip plays.
- **Audio clip.** One sound on the timeline, from an audio file or from the audio of a video file. Avoid: sound, track.
- **Mix.** The one audio stream that the encoder makes from all the audio clips.
- **Animation.** A change of the properties of a node to new values during a duration.
- **Cursor.** The time in a scene where the next call from the script adds to the timeline.
- **Mark.** A time where the player does something other than play forward. A hold mark stops the playback until the presenter gives an input. Avoid: cue, breakpoint.
- **Manifest.** The JSON data that the player needs: the scenes and the marks. It lives in the `limelight` metadata tag of the MP4.
- **Renderer.** The part that draws a frame from the timeline.
- **Encoder.** The part that sends frames to the ffmpeg program to write the MP4.
- **Player.** The program that plays the MP4 and obeys the marks in the manifest.
- **Preview.** A window that draws from the timeline with no encode, for fast iteration.
