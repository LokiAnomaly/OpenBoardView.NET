# Notices

OpenBoardView.NET
Copyright (c) 2026 Loki Δ∇∆ (LokiAnomaly) - https://github.com/LokiAnomaly/OpenBoardView.NET
Licensed under the GNU General Public License, version 3 only. See `LICENSE`.

It is based on OpenBoardView (the board file readers and behaviour were ported from it, and the icon is its own),
which is distributed under the following licence:

```
OpenBoardView is MIT Licensed

Copyright (c) 2016 Chloridite and OpenBoardView contributors


The MIT License (MIT)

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

The handling of copper traces and vias follows https://github.com/udaravima/OpenBoardView, branch
`add-copper-traces`, under the MIT licence above.

The reader for BoardView (.bv) files (`src/OpenBoardView.Core/Formats/BvReader.cs` and `JetDatabase.cs`) is ported
from https://github.com/IamMrCupp/OpenBoardView, branch `feat/bv-import`, under the MIT licence above.

The reader for Tebo-ICT View (.tvw) files (`src/OpenBoardView.Core/Formats/TvwParser.cs`) is ported from
eagleview, https://github.com/nitrocaster/eagleview, which is distributed under the following licence:

```
EagleView is MIT Licensed

Copyright (c) 2019 Pavel Kovalenko

The MIT License (MIT)

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

The software is provided "as is", without warranty of any kind, express or
implied, including but not limited to the warranties of merchantability,
fitness for a particular purpose and noninfringement. In no event shall the
authors or copyright holders be liable for any claim, damages or other
liability, whether in an action of contract, tort or otherwise, arising from,
out of or in connection with the software or the use or other dealings in the
software.
```

The sidebar icons are from Fluent System Icons, https://github.com/microsoft/fluentui-system-icons, which is
distributed under the following licence:

```
MIT License

Copyright (c) 2020 Microsoft Corporation

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated
documentation files (the "Software"), to deal in the Software without restriction, including without limitation
the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to
permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of
the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO
THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF
CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS
IN THE SOFTWARE.
```

The Android app uses Md3.Avalonia, https://github.com/ilwren/Md3.Avalonia, and the Material Symbols font by Google,
both under the Apache License, version 2.0: https://www.apache.org/licenses/LICENSE-2.0
