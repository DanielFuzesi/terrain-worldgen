# Third-party notices

Terrain Worldgen contains the third-party code listed below. Each part keeps its original licence, reproduced here and in the header of the file that carries it.

## FastNoiseLite, C# version 1.0.1

- File: Runtime/Noise/FastNoiseLite.cs
- Source: https://github.com/Auburn/FastNoise (as named in the file header)
- Copyright(c) 2020 Jordan Peck (jordan.me2@gmail.com); Copyright(c) 2020 Contributors
- Licence: MIT
- Changes: made a Burst-compatible struct ([BurstCompile]) in this package's namespace; DomainWarpType.None added.

```
MIT License

Copyright(c) 2020 Jordan Peck (jordan.me2@gmail.com)
Copyright(c) 2020 Contributors

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files(the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and / or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions :

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT.IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## FastNoiseLite, HLSL version 1.1.1

- File: Shaders/Noise/FastNoiseLite.hlsl
- Source: https://github.com/Auburn/FastNoiseLite
- Copyright(c) 2023 Jordan Peck (jordan.me2@gmail.com); Copyright(c) 2023 Contributors
- Licence: MIT
- Changes: include guard FASTNOISELITE_INCLUDED; an [unroll] attribute in _fnlCalculateFractalBounding.

```
MIT License

Copyright(c) 2023 Jordan Peck (jordan.me2@gmail.com)
Copyright(c) 2023 Contributors

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files(the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and / or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions :

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT.IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Terrain Erosion Filter

- File: Shaders/Noise/TerrainErosion.cginc
- Source: "Terrain Erosion Filter" by Rune Skovbo Johansen, https://www.shadertoy.com/view/33cXW8
- Copyright 2025 Rune Skovbo Johansen; Copyright 2023 Fewes; Copyright 2020 Clay John
- Licence: MIT
- Based on Fewes, "Terrain Erosion Noise", https://www.shadertoy.com/view/7ljcRW, and Clay John, "Eroded Terrain Noise", https://www.shadertoy.com/view/MtGcWh. The original also credits guil, "Gavoronoise", https://www.shadertoy.com/view/llsGWl, and Inigo Quilez (iq), "Noise - Gradient - 2D - Deriv", https://www.shadertoy.com/view/XdXBRH.
- Changes: listed in the file header (world units, FastNoiseLite's seeded integer hash for cells, a guard for zero slope, octaves below two mesh texels skipped).

```
Copyright 2025 Rune Skovbo Johansen
Copyright 2023 Fewes
Copyright 2020 Clay John

Permission is hereby granted, free of charge, to any person obtaining a copy of this software
and associated documentation files (the "Software"), to deal in the Software without
restriction, including without limitation the rights to use, copy, modify, merge, publish,
distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the
Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or
substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING
BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND
NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM,
DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
```

## Libre Franklin

`Assets/TerrainStaging/Fonts/LibreFranklin-Regular.ttf` and `Assets/TerrainStaging/Fonts/LibreFranklin-SemiBold.ttf` are the unchanged static fonts of Libre Franklin from https://github.com/googlefonts/Libre-Franklin (commit 310b7ee). Copyright 2020 The Libre Franklin Project Authors (https://github.com/googlefonts/Libre-Franklin). Licensed under the SIL Open Font License, Version 1.1; the full licence is in `Assets/TerrainStaging/Fonts/OFL.txt`.
