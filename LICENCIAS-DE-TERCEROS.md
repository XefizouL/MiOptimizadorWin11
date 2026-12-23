# Licencias de las piezas de otros

MiOptimizadorWin11 tiene [licencia MIT](LICENSE). Sus dos programas llevan dentro piezas hechas por otros, también con
licencia MIT. Esa licencia pide que su aviso vaya en cada copia, así que este texto va también dentro de los `.exe`: en
la ventana se abre con el botón **Licencias**, y en la versión sin ventana con `MiOptimizadorWin11-CLI.exe --licencias`.

| Pieza | Para qué sirve | Dónde va | Licencia |
| --- | --- | --- | --- |
| WPF-UI 4.3.0 y WPF-UI.Abstractions 4.3.0 | El aspecto de Windows 11 de la ventana | `MiOptimizadorWin11.exe` | MIT |
| .NET 10, con WPF | Lo que necesita el programa para funcionar sin instalar nada | Los dos | MIT |
| System.Management 10.0 | Leer el estado de seguridad del equipo (WMI) | Los dos | MIT |

Los textos de las licencias van tal cual, en inglés, porque así los publican sus autores.

## WPF-UI

https://github.com/lepoco/wpfui

```text
MIT License

Copyright (c) 2021-2025 Leszek Pomianowski and WPF UI Contributors. https://lepo.co/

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

## .NET, WPF y System.Management

https://github.com/dotnet/runtime y https://github.com/dotnet/wpf

```text
The MIT License (MIT)

Copyright (c) .NET Foundation and Contributors

All rights reserved.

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

.NET lleva a su vez piezas de otros, con sus propios avisos:

- https://github.com/dotnet/runtime/blob/main/THIRD-PARTY-NOTICES.TXT
- https://github.com/dotnet/wpf/blob/main/THIRD-PARTY-NOTICES.TXT
