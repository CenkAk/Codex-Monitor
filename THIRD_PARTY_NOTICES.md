# Third-party notices

The Windows x64 payload includes license and notice files under `licenses/`. Build-Release copies the .NET and Windows App SDK notices from the resolved runtime packages and collects applicable notices from the locked NuGet dependencies. Consult the release's CycloneDX SBOM for resolved component versions.

| Component | Terms and notices |
| --- | --- |
| Deskband11Lib | MIT license, copyright © 2026 airtaxi. [License](licenses/Deskband11Lib.txt) |
| WinUIEx | MIT license, copyright © 2021 Morten Nielsen. [License](licenses/WinUIEx.txt) |
| Satoshi Variable | ITF Free Font License, copyright © 2026 Indian Type Foundry. Builds fetch the unchanged font from Fontshare and verify its digest. The source repository does not host the font binary. [License](licenses/Satoshi-FFL.txt) · [Official font page](https://www.fontshare.com/fonts/satoshi) |
| .NET runtime | The self-contained payload includes Microsoft's runtime license and third-party notices as `dotnet-license.txt` and `dotnet-notices.txt`. [Upstream license](https://github.com/dotnet/runtime/blob/main/LICENSE.TXT) |
| Windows App SDK and WinUI 3 | The self-contained payload includes Microsoft's runtime license and notices as `windows-app-sdk-license.txt` and `windows-app-sdk-notices.txt`. [Windows App SDK](https://github.com/microsoft/WindowsAppSDK) |
| Inno Setup | Setup is produced with Inno Setup 6.7.4. The compiler is a build tool. [Pinned license](https://raw.githubusercontent.com/jrsoftware/issrc/is-6_7_4/license.txt) · [Commercial licensing](https://jrsoftware.org/inno-setup/purchase) |

The monitor uses the SQLite library that ships with Windows and the Codex App Server from a separately installed Codex distribution. The rights and notices for those components follow their respective distributions.
