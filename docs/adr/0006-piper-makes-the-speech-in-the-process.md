# 6. Piper makes the speech in the process

## Context

The speech programs of the three platforms have different voices, and the usual program of Linux sounds like a machine. A person who starts with Limelight must get a good voice with no setup, and the same voice on each platform.

## Decision

The speech engine "piper" makes the speech in the process with the sherpa-onnx library and a Piper voice. Limelight downloads a voice on its first use from the model release of sherpa-onnx, and keeps it in the cache folder of the user.

- The engine is in its own project, `Limelight.Piper`. Only the command-line program refers to it. The player gets its audio from the bundle, thus it does not get 40 MB of native library.
- The version of sherpa-onnx is 1.13.8. From version 2.0.0, the library does not hold espeak-ng, which changes a text into the phonemes that a Piper voice needs.
- The engine "auto" stays the default. It needs no download, and the scripts that exist keep their timing.

## Consequences

- The first sentence with a new voice needs a network connection and downloads about 64 MB.
- The native library holds espeak-ng, which has the GPL version 3 license. A release of the command-line program must obey that license.
- A voice file has no fixed hash in Limelight, because the release replaces its files at times. The download uses HTTPS.
- Each voice has its own license, and some voices do not permit commercial use.
