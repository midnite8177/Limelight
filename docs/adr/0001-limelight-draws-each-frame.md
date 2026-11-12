# 1. Limelight draws each frame, and ffmpeg only decodes and encodes

An earlier try used ffmpeg filter graphs for the composition, and they were difficult to write and weak for animation. The renderer draws each frame with SkiaSharp as a function of the timeline and a time, and the ffmpeg program only decodes assets and encodes the output. This makes the output deterministic, lets tests compare pixels, and lets the preview draw with no encode.
