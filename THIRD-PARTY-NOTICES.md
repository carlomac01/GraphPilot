# Third-Party Notices

GraphPilot includes or redistributes the third-party components listed below. Each is used under its own licence; the GraphPilot project licence does not apply to them. Inventory reviewed 2026-12-02 against the published Arm64 build (`dotnet list package --include-transitive` plus the files in the publish folder). Re-check before every public release.

## Open-source components

| Component | Version | Licence | Copyright | Source |
|---|---|---|---|---|
| Microsoft.Identity.Client (MSAL.NET) | 4.93.0 | MIT | © Microsoft Corporation | https://github.com/AzureAD/microsoft-authentication-library-for-dotnet |
| Microsoft.Identity.Client.Extensions.Msal | 4.93.0 | MIT | © Microsoft Corporation | https://github.com/AzureAD/microsoft-authentication-library-for-dotnet |
| Microsoft.IdentityModel.Abstractions | 8.14.0 | MIT | © Microsoft Corporation | https://github.com/AzureAD/azure-activedirectory-identitymodel-extensions-for-dotnet |
| System.Security.Cryptography.ProtectedData | 4.5.0 | MIT | © .NET Foundation and Contributors | https://github.com/dotnet/corefx |
| Microsoft.Extensions.DependencyInjection, .Abstractions, Logging, Logging.Abstractions, Options, Primitives | 10.0.15 | MIT | © Microsoft Corporation | https://github.com/dotnet/dotnet |
| CommunityToolkit.Mvvm | 8.4.2 | MIT | © .NET Foundation and Contributors | https://github.com/CommunityToolkit/dotnet |
| WinRT.Runtime (C#/WinRT) | 2.2.0 | MIT | © Microsoft Corporation | https://github.com/microsoft/CsWinRT |
| Markdig | 1.6.0 | BSD-2-Clause (full text below) | © Alexandre Mutel | https://github.com/xoofx/markdig |
| .NET runtime (self-contained builds) | 10.0.15 | MIT plus third-party notices | © .NET Foundation and Contributors | `licenses/dotnet/LICENSE.txt`, `licenses/dotnet/THIRD-PARTY-NOTICES.txt` in each build |

## Microsoft components under Microsoft licence terms

| Component | Version | Licence | Shipped notices |
|---|---|---|---|
| Windows App SDK (WinUI, Foundation, InteractiveExperiences, Base) | 2.6.5 | Microsoft Software License Terms – Microsoft Windows App SDK (proprietary, redistributable) | `licenses/WindowsAppSDK/LICENSE.txt`, `NOTICE-WinUI.txt`, `NOTICE-Base.txt` |
| Microsoft Edge WebView2 loader and projection (via WinUI) | 1.0.3719.77 | BSD-style licence (Microsoft Corporation) | `licenses/WebView2/LICENSE.txt`, `licenses/WebView2/NOTICE.txt` |
| Windows SDK .NET projection (Microsoft.Windows.SDK.NET.dll) | 10.0.19041.55 | Microsoft Windows SDK licence terms (<https://aka.ms/WinSDKLicenseURL>) | see link |

### Windows App SDK terms that apply to binary releases

The Windows App SDK files are "distributable code" under section 3 of Microsoft's licence. Anyone who distributes GraphPilot binaries must meet section 3(b):

- add significant primary functionality (GraphPilot does);
- require distributors and end users to agree to terms that protect the distributable code and Microsoft at least as much as Microsoft's licence; and
- indemnify Microsoft as described in section 3(b)(iii).

By installing or using a GraphPilot binary build, you agree that the Windows App SDK components it contains are licensed to you under the Microsoft Software License Terms in `licenses/WindowsAppSDK/LICENSE.txt`, not under the GraphPilot licence.

These obligations fall on whoever distributes GraphPilot binary builds.

## Markdig: BSD 2-Clause

Markdig renders the notices, dependency list and privacy statement inside the app.

```
Copyright (c) 2016-2026, Alexandre Mutel
All rights reserved.

Redistribution and use in source and binary forms, with or without modification
, are permitted provided that the following conditions are met:

1. Redistributions of source code must retain the above copyright notice, this
   list of conditions and the following disclaimer.

2. Redistributions in binary form must reproduce the above copyright notice,
   this list of conditions and the following disclaimer in the documentation
   and/or other materials provided with the distribution.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE
FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR
SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY,
OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```

## MIT License text (applies to each MIT component above)

```
MIT License

Copyright (c) <year> <copyright holders listed above>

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

## Code adapted from CombPilot

Some UI plumbing (window chrome, window services, the in-app Markdown document viewer and the icon-generator approach) is adapted from **CombPilot**, an application by the same author, licensed Apache-2.0 (Copyright (c) 2026 Carlo Cunanan). The adapted files say so in a header comment.

## Fonts and icons

GraphPilot draws its icons from the **Segoe Fluent Icons** font installed with Windows and uses the Windows system fonts (Segoe UI Variable, Cascadia Mono / Consolas). These fonts are **not** bundled or redistributed. The application icon is original artwork generated by `tools/AssetGenerator` from geometry defined in its source.

## Trademarks

Microsoft, Microsoft Intune, Microsoft Entra, Microsoft Graph, Windows and PowerShell are trademarks of the Microsoft group of companies. GraphPilot is an independent project, not affiliated with or endorsed by Microsoft.
