#ifndef AppVersion
  #define AppVersion "0.9.0"
#endif
#ifndef WindowsVersion
  #define WindowsVersion "0.9.0.0"
#endif
#ifndef PublishDirectory
  #error Specify the complete self-contained x64 publish folder with /DPublishDirectory.
#endif

[Setup]
AppId={{4C80BA7D-B501-4030-8EF0-97758B55FE92}
AppName=Kesila Codex Monitor
AppVersion={#AppVersion}
AppPublisher=Kesila Studio
UninstallDisplayName=Kesila Codex Monitor
UninstallDisplayIcon={code:PayloadExecutable}
SetupIconFile={#PublishDirectory}\Assets\Branding\Kesila.ico
VersionInfoCompany=Kesila Studio
VersionInfoProductName=Kesila Codex Monitor
VersionInfoVersion={#WindowsVersion}
VersionInfoProductTextVersion={#AppVersion}
DefaultDirName={localappdata}\Programs\Kesila Codex Monitor
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0.26100
SetupMutex=Local\Kesila.CodexMonitor.Installer.v1
UsePreviousTasks=no
CloseApplications=no
RestartApplications=no
OutputBaseFilename=Kesila-Codex-Monitor-v{#AppVersion}-win-x64-Setup
Compression=lzma2/fast
SolidCompression=yes
WizardStyle=modern
LanguageDetectionMethod=uilanguage

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "tr"; MessagesFile: "compiler:Languages\Turkish.isl"

[CustomMessages]
en.StartupGroup=Windows startup
tr.StartupGroup=Windows başlangıcı
en.StartupKeep=Keep the current preference
tr.StartupKeep=Mevcut tercihi koru
en.StartupOn=Start Kesila Codex Monitor when I sign in
tr.StartupOn=Oturum açtığımda Kesila Codex Monitor’ü başlat
en.StartupOff=Do not start Kesila Codex Monitor when I sign in
tr.StartupOff=Oturum açtığımda Kesila Codex Monitor’ü başlatma
en.LaunchMonitor=Start Kesila Codex Monitor
tr.LaunchMonitor=Kesila Codex Monitor’ü başlat
en.CloseMonitorForUpgrade=Kesila Codex Monitor could not close safely. Open it from the taskbar or notification area, choose Monitor settings, then Exit monitor. Close this window and try again.
tr.CloseMonitorForUpgrade=Kesila Codex Monitor güvenle kapatılamadı. Uygulamayı görev çubuğundan veya bildirim alanından açın. İzleyici ayarları menüsünden İzleyiciden çık seçeneğini seçin. Bu pencereyi kapatıp yeniden deneyin.
en.NewerVersionInstalled=A newer version of Kesila Codex Monitor is already installed. Use that version or a newer installer.
tr.NewerVersionInstalled=Kesila Codex Monitor’ün daha yeni bir sürümü zaten yüklü. Bu sürümü veya daha yeni bir yükleyiciyi kullanın.
en.CannotReadHistory=Setup could not read the local quota history format. The existing history was left in place.
tr.CannotReadHistory=Kurulum yerel kota geçmişinin biçimini okuyamadı. Mevcut geçmiş korundu.
en.NewerHistoryFormat=This installer is older than the saved quota history format. Use a newer version of Kesila Codex Monitor.
tr.NewerHistoryFormat=Kaydedilen kota geçmişi daha yeni bir biçim kullanıyor. Kesila Codex Monitor’ün daha yeni bir sürümünü yükleyin.
en.BackupFailed=Setup could not back up the monitor’s local data. Check available space and folder access, then try again.
tr.BackupFailed=Yerel izleyici verileri yedeklenemedi. Boş disk alanını ve klasör erişimini kontrol edip yeniden deneyin.
en.UnsafeInstallPath=Setup requires normal local folders for the program and its data. Check that neither path uses a symbolic link or junction.
tr.UnsafeInstallPath=Kurulum için program ve veri konumları yerel klasörler olmalıdır. Sembolik bağlantı veya bağlantı noktası kullanmadığınızdan emin olun.
en.StartupChangeFailed=The monitor is installed. Windows startup could not be updated. Check Start with Windows in monitor settings.
tr.StartupChangeFailed=İzleyici yüklendi ancak Windows başlangıç tercihi güncellenemedi. İzleyici ayarlarında Windows ile başlat seçeneğini kontrol edin.
en.ActivationFailed=Setup copied the new files but could not update the Start menu shortcut. The prior version remains available.
tr.ActivationFailed=Kurulum yeni dosyaları kopyaladı ancak Başlat menüsü kısayolunu güncelleyemedi. Önceki sürümü kullanmaya devam edebilirsiniz.
en.DeleteLocalData=Also delete the saved settings, quota history, local diagnostics, and upgrade backups? Select No to keep them.
tr.DeleteLocalData=Kaydedilen ayarlar, kota geçmişi, yerel tanılama kayıtları ve yükseltme yedekleri de silinsin mi? Bunları korumak için Hayır’ı seçin.

[Tasks]
Name: startupkeep; Description: "{cm:StartupKeep}"; GroupDescription: "{cm:StartupGroup}"; Flags: exclusive
Name: startup; Description: "{cm:StartupOn}"; GroupDescription: "{cm:StartupGroup}"; Flags: exclusive unchecked
Name: nostartup; Description: "{cm:StartupOff}"; GroupDescription: "{cm:StartupGroup}"; Flags: exclusive unchecked

[Files]
Source: "{#PublishDirectory}\*"; DestDir: "{code:PayloadDirectory}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "*.pdb,.kesila-payload-v1"; AfterInstall: RememberInstalledFile

[Run]
Filename: "{code:PayloadExecutable}"; Description: "{cm:LaunchMonitor}"; Flags: nowait postinstall skipifsilent; Check: OfferLaunch

[Code]
#include "Lifecycle.iss"
