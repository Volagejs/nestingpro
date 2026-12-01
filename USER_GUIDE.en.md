# Nesting Pro user guide

Nesting Pro previews laser and CNC layouts from CorelDRAW curves and writes production vectors. Sizes are in millimetres. See the [installation guide](INSTALLATION.md) for CorelDRAW and toolbar setup.

1. Select closed cutting curves in CorelDRAW 2021, including their holes. Open **True Shape**, **Rectangle** or **Multiply** from the corresponding macro. The Start menu shortcut opens a standalone sample workspace.
2. Enter sheet dimensions, edge padding and minimum spacing. For a custom sheet, mark its selected object ID as a container in **Layout**.
3. Select **Recalculate** to create a current preview. Preparation is available under **Advanced**. Use **Manual** to drag a part or enter its X/Y coordinates and angle. **Stock** displays measured areas.
4. Review the preview and choose **Apply**. Partial output requires separate approval. The layout is written to new CorelDRAW pages. One Ctrl+Z reverses the approved write.

**Smart Divide** keeps holes with their outer contours. Review intersecting or touching curves before proceeding. Use confirmed outer and hole pairs when repairing disconnected contours.

**CAD Tools** previews corner operations and toolpaths. Set the method and its radius, diameter or tool size as applicable. **Show original** displays the source shapes.

Import the [150x300 krom preset](samples/150x300-krom.json) to use a 1490 × 2990 mm sheet, 10 mm padding and 2 mm spacing. The [sample SVG](samples/holed-sheet.svg) contains an irregular holed sheet and a curved cut part. Check the dimensions after importing it into CorelDRAW and mark the sheet separately from the part.
