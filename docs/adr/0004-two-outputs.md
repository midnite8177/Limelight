# 4. Limelight has two outputs: a linear MP4 and a live presentation

This replaces the statement in ADR 2 that the interactive output is one MP4.

A scene that stays alive at a mark needs two clocks, and an MP4 has one. The interactive output is thus a bundle from the compile command, which a live player draws from the timeline, with ambient nodes and audio on the elapsed clock. The other output is a linear MP4 for video players and video services.

An earlier form of this decision had a third output: the MP4 with frame control from its manifest, for a player that stops at hold marks and repeats loops in the file. The live player does all of that and more, thus Limelight does not build that player. The MP4 still holds the manifest as information.

The preview is for iteration and runs the script. The live player does not run the script: the compile command prepares the timeline and the assets for speed.
