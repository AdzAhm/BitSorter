# BitSorter without Unity: the main workbench

**Asked by Ahmad, 2026-12-24:** the same BitSorter, "but without unity at all". A web app, with an optional download later.
A bare new web page was tried first and rejected: "the unity version I made looked and felt better".

**Done when** the whole workbench runs in a browser with no Unity in it, stands beside the published 5.1.0 at the same
window size, and Ahmad says whether it feels the same. Nothing past that is built until then.

## Design
- The four pure layers (`SystemVerilog`, `Sim`, `Board`, `ViewModel`) are used as they are.
- `Assets/Scripts/View` is compiled as it is too. It asks Unity for about seventy types; `App/Engine` is our own small
  implementation of those, written from their public behaviour and holding none of Unity's code.
- The drawings (circuit, waves, legend, minimap) are the same triangles, drawn with WebGL 2 and blended in linear light.
- The shell (buttons, panels, fields, menus) becomes page elements, laid out by the browser's flexbox.
- The code editor is the CodeMirror bundle the browser build already has.
- `App/Browser` starts it all and `App/page` is the page round it. One call into the page a frame carries what changed.

## Not in this step
The download, phones, changes to the look, and moving `Assets/Scripts/View` off Unity's names.

## Tested by
The same build under plain .NET for what needs no page; the page itself driven with a real mouse and keyboard; and
screenshots of both versions in the same states.
