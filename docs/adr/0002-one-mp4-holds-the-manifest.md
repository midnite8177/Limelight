# 2. The interactive output is one MP4 that holds the manifest

ADR 4 changes this: the MP4 with a manifest is one of two interactive outputs.

An interactive presentation must hold, loop and jump, but a live renderer on the presentation computer is a risk. The tool renders all frames to one MP4, puts a keyframe at each mark, and stores the manifest in the `limelight` metadata tag. The player seeks in that file. The cost is that an interactive presentation cannot show live data.
