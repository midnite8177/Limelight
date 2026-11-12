# 3. Jint runs the script one time to record the timeline

The script language is JavaScript because LLMs write it well. Jint is pure C#, thus the tool needs no native script engine on any platform. The script does not run for each frame. It runs one time and records a timeline, thus the tool can seek, examine and split the result.

The script runs as a JavaScript module, thus it can import templates from other files with the standard `import` statement.
