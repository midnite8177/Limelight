---
author: an example
---

# Limelight

Presentations from a script.

## Why a script

- A script is text, thus an **LLM** can write it.
- One file gives a video and a live presentation.
- A change to the script shows in the [preview](https://example.com) immediately.

<!-- Say that a comment in the outline is a note for the presenter. -->

## A scene is one call

The library of parts adds a full scene with one call.

```js
import { start, listScene } from "limelight/parts";

start();
listScene("why", "Why a script", ["A script is text."]);
```

## The result

![A sheet of frames](assets/explainer-sheet.png)

Each frame comes from the script.

## How to continue

1. Run `limelight preview` on the script.
2. Change a scene, and look at the window.
3. Run `limelight render` to make the MP4.

<!-- Run the three commands in a terminal, if the audience has time. -->

## Thank you
