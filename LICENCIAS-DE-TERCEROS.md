# Licencias de las piezas de otros

MiOptimizadorWin11 tiene la licencia PolyForm Noncommercial 1.0.0 ([LICENSE](LICENSE),
https://polyformproject.org/licenses/noncommercial/1.0.0): se puede usar, cambiar y compartir gratis, pero no vender ni
usar con fines comerciales sin permiso del autor. Las versiones de la 1.0.0 a la 2.1.1 se publicaron con licencia MIT y la
conservan.

Required Notice: Copyright 2026 XefizouL (https://github.com/XefizouL/MiOptimizadorWin11)

Sus dos programas llevan dentro piezas hechas por otros, que conservan su propia licencia: la MIT. Esa licencia pide que
su aviso vaya en cada copia, así que este texto va también dentro de los `.exe`: en la ventana se abre con el botón
**Licencias**, y en la versión sin ventana con `MiOptimizadorWin11-CLI.exe --licencias`.

| Pieza | Para qué sirve | Dónde va | Licencia |
| --- | --- | --- | --- |
| WPF-UI 4.3.0 y WPF-UI.Abstractions 4.3.0 | El aspecto de Windows 11 de la ventana | `MiOptimizadorWin11.exe` | MIT |
| .NET 10, con WPF | Lo que necesita el programa para funcionar sin instalar nada | Los dos | MIT |
| System.Management 10.0, con System.CodeDom 10.0 | Leer el estado de seguridad del equipo (WMI) | Los dos | MIT |

Las pruebas automáticas usan además xunit y xunit.runner.visualstudio (licencia Apache-2.0) y Microsoft.NET.Test.Sdk
(MIT). No van dentro de los `.exe`.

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

## .NET, WPF, System.Management y System.CodeDom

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
