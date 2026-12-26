---
id: file-operator-reload
title: File-Backed Operators Reload When the File Changes
scope: graph-window
tags: [user, essential, edge]
added: 2026-12-03
added-in-version: 4.4
prerequisites:
  - An empty project is open in the editor.
  - A file manager (e.g. Windows Explorer) is open.
  - An image editor or any tool that can save a PNG, OBJ or glTF file.
---

Check that editing a project asset updates the graph without changing its path.

## Step: Rewriting a project image

**Action:**
Create a project asset PNG (e.g. drag any image into the project's Assets window), add a
[ui:LoadImage] operator and point its *Path* at that file. Enable *Cache Resources* and render it in the output
window. Then overwrite the file with a visibly different image from your image editor.

**Expected:**
- Within about a second, the output shows the new image — no undo, reconnect or restart.
- The operator's status does not report an error.

## Step: Mesh and scene files

**Action:**
Add a [ui:LoadObjEdges] and a [ui:LoadGltf] operator pointing at the corresponding project asset, render it,
then modify and save the same file on disk (e.g. move a vertex or change the material).

**Expected:**
- The output changes to match the saved file within about a second.

## Step: Saving through a rename

**Action:**
Repeat the project image step with an editor that writes a temporary file and renames it
over the original (many image editors and exporters do this), or rename the file in the file
manager and then edit it at the new name.

**Expected:**
- The output follows the new contents.
- After renaming, further saves at the new name still reload the output.

## Step: Rewriting a file outside the project

**Action:**
Save a PNG somewhere outside the project, e.g. your Desktop. Point a second [ui:LoadImage]
at it, render it, then overwrite that PNG with a different image. Repeat with a PNG in a linked folder.

**Expected:**
- The output switches to the new image within about a second.
- The node keeps working after the save; it does not stay stuck on the previous image.
