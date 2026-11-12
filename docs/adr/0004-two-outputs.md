# 4. Limelight has three outputs

This replaces the statement in ADR 2 that the interactive output is only one MP4.

A scene that stays alive at a mark needs two clocks, and an MP4 has one. Limelight thus has three outputs. The first is a linear MP4. The second is the same MP4 with frame control from its manifest: a player stops at hold marks and repeats loops in the file, but music in a loop starts again. The third is a bundle from the compile command, which a live player draws from the timeline, with ambient nodes and audio on the elapsed clock.

The preview is for iteration and runs the script. The live player does not run the script: the compile command prepares the timeline and the assets for speed.
