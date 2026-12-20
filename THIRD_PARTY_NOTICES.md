# Third-party notices

TouchCraft is released under the MIT License (see `LICENSE`). It adapts code and ideas from the
following MIT-licensed open-source projects.

## EdgePad — https://github.com/lyfZhixing/edgepad

- `TouchpadSource.cs` is adapted from EdgePad's `TouchpadSource.cs`: the Precision Touchpad frame
  assembler, HID value-capability parsing, raw input report reading and device diagnostics are
  derived from it. TouchCraft's version registers only the touchpad collection and drops the
  mouse/keyboard collection handling.
- Parts of `Native.cs` (HID setup, HidP declarations, RAWINPUT structures, INPUT structs) come from
  EdgePad's `Native.cs`.
- The three-finger pinch thresholds and guard shape in `GestureEngine.UpdatePinch` follow EdgePad's
  `Engine.cs` (`PinchInRatio`, `PinchOutRatio`, `MinPinchDelta`, `PinchMaxDrift` and the
  drift-vs-spread-change rule), re-expressed in millimetres.
- The `ClipCursor` 1×1 freeze idea comes from EdgePad's README.

```
MIT License

Copyright (c) 2026 lyfZhixing

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## touch — https://github.com/SumirSeth/touch

- `GestureEngine.cs`'s single-finger edge and corner recogniser is a C# port of the corresponding
  parts of `crates/engine/src/gestures.rs` (edge candidates, 3 mm engagement with 2:1 direction
  bias, 6 mm abandon distance, corner 1.5 mm stillness tolerance and 450 ms default hold, carry /
  per-step adjustment model, one-owner-per-touch-cycle rule). The default mapping ideas (left edge
  volume, right edge brightness, corner hold actions) and the "freeze cursor" option were inspired
  by it.

```
MIT License

Copyright (c) 2026 Sumir Seth

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Other references (ideas only, no code copied)

- Pady — https://github.com/lumidren/Pady (per-app profiles, toast/monitor presentation ideas)
- GestureSign V2 — https://github.com/Tomclanc/GestureSignv2 ; original GestureSign —
  https://github.com/TransposonY/GestureSign (trajectory gesture catalogue and per-app idea)
- kamektx/TouchpadGestures_Advanced, emoacht/RawInput.Touchpad, ichisadashioko/windows-touchpad
  (predecessor raw-input parsing approaches; used only as background reading)
- l41n-pr0t0/TouchpadFlow (cross-platform edge gesture comparison)

## NuGet packages

- `System.Management` (MIT, .NET Foundation) — classic WMI brightness queries/invocation.
- `Microsoft.Management.Infrastructure` is not referenced by TouchCraft (used only by a local
  diagnostic probe).
