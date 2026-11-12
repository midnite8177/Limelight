# 5. The live player decodes video with OpenH264 and audio with Concentus

A package must play on a computer that has no ffmpeg, and a bundle must be small enough to share. A full ffmpeg program adds about 100 MB to a package, and a small ffmpeg build needs a build system for three platforms. A bundle thus holds H.264 in the baseline profile and Opus. The live player decodes the video with the OpenH264 library, which Cisco publishes as a binary of about 1 MB for each platform, and the audio with Concentus, which is a decoder in C#. The script side still uses ffmpeg, because it must read all formats.

The cost is the baseline profile, which compresses less than the high profile, and a decode on the CPU only. Cisco pays the H.264 patent fees for the binary that Cisco distributes. A copy of that binary in a package possibly does not have that cover, thus the player can also download the binary from Cisco itself.
