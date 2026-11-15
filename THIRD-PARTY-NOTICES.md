# Third-party notices

Limelight has the MIT license. See `LICENSE`. This file lists the other parts that Limelight uses, and the license of each part.

## Parts that a Limelight program contains

| Part | License | Source |
| --- | --- | --- |
| SkiaSharp, with the Skia library | MIT, and BSD 3-Clause for Skia | https://github.com/mono/SkiaSharp |
| SkiaSharp.Skottie, with SkiaSharp.SceneGraph and SkiaSharp.Resources | MIT, and BSD 3-Clause for Skia | https://github.com/mono/SkiaSharp |
| Jint | BSD 2-Clause | https://github.com/sebastienros/jint |
| Acornima, which Jint uses | BSD 3-Clause | https://github.com/adams85/acornima |
| Concentus | BSD 3-Clause, the license of Opus | https://github.com/lostromb/concentus |
| Concentus.Oggfile | MIT | https://github.com/lostromb/concentus.oggfile |
| SharpZipLib | MIT | https://github.com/icsharpcode/SharpZipLib |
| QRCoder | MIT | https://github.com/Shane32/QRCoder |
| Svg.Skia, with Svg.Model, Svg.Animation, Svg.SceneGraph and ShimSkiaSharp | MIT | https://github.com/wieslawsoltes/Svg.Skia. Only the command-line program contains it. |
| Svg.Custom | Microsoft Public License | https://github.com/wieslawsoltes/Svg.Skia. Only the command-line program contains it. |
| ExCSS | MIT | https://github.com/TylerBrinks/ExCSS. Only the command-line program contains it. |
| HarfBuzzSharp, with the HarfBuzz library | MIT | https://github.com/mono/SkiaSharp. Only the command-line program contains it. |
| ppy.SDL3-CS, with the SDL3 library | MIT, and zlib for SDL3 | https://github.com/ppy/SDL3-CS |
| Inter, a typeface | SIL Open Font License 1.1 | `src/Limelight.Core/Fonts/Inter-LICENSE.txt` |
| JetBrains Mono, a typeface | SIL Open Font License 1.1 | `src/Limelight.Core/Fonts/JetBrainsMono-LICENSE.txt` |
| The .NET runtime, in a published program | MIT | https://github.com/dotnet/runtime |

## Parts that Limelight downloads or runs, and does not contain

| Part | License | How Limelight uses it |
| --- | --- | --- |
| OpenH264 | BSD 2-Clause | Limelight downloads the library from Cisco and loads it to decode video. Cisco gives the binary with its own conditions: https://www.openh264.org/BINARY_LICENSE.txt |
| ffmpeg and ffprobe, the build of the jellyfin-ffmpeg project | GPL version 3, with the x264 encoder | The command-line program downloads the build from github.com/jellyfin/jellyfin-ffmpeg on its first use, or the user installs an ffmpeg. Limelight runs them as separate processes and does not link them. |
| The sherpa-onnx speech program, which holds espeak-ng | Apache 2.0, and GPL version 3 for espeak-ng | For the speech engine "piper", Limelight downloads the program from the sherpa-onnx project and runs it as a separate process. |
| The TypeScript compiler | Apache 2.0 | For a script in TypeScript, Limelight downloads the compiler from the npm registry and runs it inside its script engine. |
| The MathJax library | Apache 2.0 | For a formula, Limelight downloads the library from the npm registry and runs it inside its script engine. |
| The Kokoro speech model | Apache 2.0 | For the speech engine "kokoro", Limelight downloads the model from the sherpa-onnx project. The speech program runs it. |
| Piper voices | Each voice has its own license | Limelight downloads a voice when a script names it. Read the license of a voice before you publish its speech. |
| The speech programs of the computer | The license of the operating system | Limelight runs `say`, `espeak-ng` or the speech of Windows as a separate process. |

A folder from the `package` command does not contain the OpenH264 library. The player downloads the library from Cisco on its first start. With the `--include-decoder` option, the folder contains the library, and the conditions of Cisco for that binary apply to a person who gives that folder to other persons.

## Files in the examples

| File | License | Source |
| --- | --- | --- |
| `examples/assets/promo/music.m4a`: "Digital Lemonade" by Kevin MacLeod | Creative Commons Attribution 4.0, https://creativecommons.org/licenses/by/4.0/ | https://incompetech.com. The file has a different format and a lower bit rate than the source. A video that uses it must give this credit. |
| `examples/assets/promo/*.svg`: icons from Lucide | ISC. Copyright (c) Lucide Icons and Contributors. Some icons come from Feather: MIT, Copyright (c) 2013-present Cole Bemis. | https://lucide.dev/license. The files have a white stroke in place of the current color. |
| `examples/assets/promo/earth-wide.mp4`, `earth.mp4`, `launch-wide.mp4`, `launch.mp4` and `flame.mp4`: parts of "Spinning Earth with clouds, atmosphere, and night lights" and of "Artemis I Isolated Launch Views" | NASA material has no copyright in the United States. A use must not show that NASA supports a product. | NASA, https://svs.gsfc.nasa.gov/5570 and https://images.nasa.gov (the video KSC-20221116-MH-AJN01-0001-Artemis_I_Isolated_Launch_Views-3314595). The files are short parts with a smaller size. |
| `examples/assets/promo/business-chart.json`: the Lottie animation "Business chart" by nanoagency | The author asks for the credit "Business chart by nanoagency". Read the license of the file at its source before you use it in other work. | The owner of this repository got the file. A video that uses it must give this credit. |
| The speech of `examples/promo.js`: the voice bm_fable of the Kokoro model | Apache 2.0 | https://huggingface.co/hexgrad/Kokoro-82M |
