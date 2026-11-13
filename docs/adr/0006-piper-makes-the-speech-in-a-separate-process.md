# 6. Piper makes the speech in a separate process

## Context

The speech programs of the three platforms have different voices, and the usual program of Linux sounds like a machine. A person who starts with Limelight must get a good voice with no setup, and the same voice on each platform.

A Piper voice needs espeak-ng, which changes a text into phonemes. espeak-ng has the GPL version 3 license. Limelight has the MIT license, and a release of Limelight must contain no GPL code.

## Decision

The speech engine "piper" runs the speech program of sherpa-onnx as a separate process, one time for each sentence. Limelight downloads that program and each voice on their first use, and keeps them in the cache folder of the user.

- Limelight does not contain the speech program and does not load its library. The two programs communicate only through the arguments of the process and a WAV file.
- The version of sherpa-onnx is 1.13.8, and Limelight compares each download of the program with a fixed hash. From version 2.0.0, the program does not hold espeak-ng.
- The engine "auto" stays the default. On macOS and Windows, it uses the speech program of the computer, which needs no download and keeps the timing of the scripts that exist. On Linux, it uses the piper engine, because espeak-ng sounds like a machine. If the download fails and the computer has espeak-ng, "auto" uses espeak-ng.

## Consequences

- The first sentence needs a network connection. It downloads about 20 MB for the program and about 64 MB for a voice.
- Each new sentence starts a process that loads the voice, which adds about one second. The speech cache hides that time after the first run.
- A voice file has no fixed hash in Limelight, because the release replaces its files at times. The download uses HTTPS.
- Each voice has its own license, and some voices do not permit commercial use.
- A link of the sherpa-onnx library into Limelight is not permitted, although it is faster.
