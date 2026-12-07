namespace Kesila.Monitor;

internal static partial class Loc
{
    static partial void AddAdditionalTurkish(Dictionary<string, string> translations)
    {
        translations["Storage"] = "Depolama";
        translations["Local storage"] = "Yerel depolama";
        translations["Reading storage…"] = "Depolama okunuyor…";
        translations["Storage management is unavailable in demo mode."] = "Demo modunda depolama yönetimi kullanılamaz.";
        translations["History: {0:0.##} MiB\nUpgrade backups: {1} ({2:0.##} MiB)\nStaged updates: {3} ({4:0.##} MiB)\nDiagnostic logs: {5:0.##} MiB\nInstalled payloads: {6}"] =
            "Geçmiş: {0:0.##} MiB\nYükseltme yedekleri: {1} ({2:0.##} MiB)\nHazırlanan güncellemeler: {3} ({4:0.##} MiB)\nTanılama günlükleri: {5:0.##} MiB\nKurulu sürümler: {6}";
        translations["Removed {0} eligible folders."] = "Temizliğe uygun {0} klasör kaldırıldı.";
        translations["Local storage could not be read or cleaned."] = "Yerel depolama okunamadı veya temizlenemedi.";
        translations["Staged updates"] = "Hazırlanan güncellemeler";
        translations["Remove unused installer downloads older than 30 days."] = "30 günden eski kullanılmayan yükleyicileri kaldırın.";
        translations["Clean staged updates"] = "Hazırlanan güncellemeleri temizle";
        translations["Upgrade backups"] = "Yükseltme yedekleri";
        translations["History cleared in Settings can remain in earlier backups."] = "Ayarlardan silinen geçmiş eski yedeklerde kalabilir.";
        translations["Clean older backups"] = "Eski yedekleri temizle";
        translations["Delete older upgrade backups?"] = "Eski yükseltme yedekleri silinsin mi?";
        translations["This deletes recognized backups older than 30 days. The two newest backups, active history, and settings are kept."] =
            "30 günden eski tanınan yedekler silinir. En yeni iki yedek, etkin geçmiş ve ayarlar korunur.";
        translations["Kesila Codex Monitor setup"] = "Kesila Codex Monitor kurulumu";
        translations["Kesila Codex Monitor Settings"] = "Kesila Codex Monitor Ayarları";
        translations["Your Codex quotas at a glance"] = "Codex kotalarınız bir bakışta";
        translations["The monitor discovers Codex Desktop and uses its existing sign-in to read quotas."] =
            "İzleyici, Codex Desktop'ı bulur ve kotaları okumak için mevcut oturumunuzu kullanır.";
        translations["Verify Codex connection"] = "Codex bağlantısını doğrula";
        translations["Codex connection"] = "Codex bağlantısı";
        translations["Step {0} of 3"] = "3 adımdan {0}. adım";
        translations["Available Windows taskbars: {0}"] = "Kullanılabilir Windows görev çubukları: {0}";
        translations["Privacy"] = "Gizlilik";
        translations["Quota history stays on this PC. The monitor does not collect prompts or sign-in credentials."] =
            "Kota geçmişi bu bilgisayarda kalır. İzleyici, istemlerinizi veya oturum açma bilgilerinizi toplamaz.";
        translations["Make it yours"] = "Kişiselleştirin";
        translations["Taskbar and appearance"] = "Görev çubuğu ve görünüm";
        translations["Taskbar display"] = "Görev çubuğu ekranı";
        translations["Taskbar preview"] = "Görev çubuğu önizlemesi";
        translations["Startup and notifications"] = "Başlangıç ve bildirimler";
        translations["Preferences"] = "Tercihler";
        translations["Remaining quota alerts"] = "Kalan kota uyarıları";
        translations["New alerts are set at 25%, 10%, and 5% remaining. You can adjust them in Settings."] =
            "Yeni uyarılar, kalan kota %25, %10 ve %5 olduğunda gösterilir. Eşikleri Ayarlar'da değiştirebilirsiniz.";
        translations["Back"] = "Geri";
        translations["Continue"] = "Devam";
        translations["Skip setup"] = "Kurulumu atla";
        translations["Finish setup"] = "Kurulumu tamamla";
        translations["On"] = "Açık";
        translations["Off"] = "Kapalı";
        translations["Settings could not be saved."] = "Ayarlar kaydedilemedi.";
        translations["Display language"] = "Görüntüleme dili";
        translations["Use Windows language"] = "Windows dilini kullan";
        translations["Restart the monitor to apply a different language."] = "Dil değişikliğini uygulamak için izleyiciyi yeniden başlatın.";
        translations["Getting started"] = "Başlarken";
        translations["Review the optional setup and your preferences."] = "İsteğe bağlı kurulumu ve tercihlerinizi gözden geçirin.";
        translations["Open setup guide"] = "Kurulum rehberini aç";
        translations["Version {0} · Kesila Studio"] = "Sürüm {0} · Kesila Studio";
        translations["Product information"] = "Ürün bilgileri";
        translations["Independent Windows utility for Codex quotas. No OpenAI affiliation."] =
            "Codex kotaları için bağımsız Windows uygulaması. OpenAI ile bağlantısı yoktur.";
        translations["Update status"] = "Güncelleme durumu";
        translations["Third-party licenses"] = "Üçüncü taraf lisansları";
        translations["Review Satoshi Variable and dependency notices."] = "Satoshi Variable ve bağımlılık bildirimlerini inceleyin.";
        translations["Open licenses"] = "Lisansları aç";
        translations["The licenses folder could not be opened."] = "Lisans klasörü açılamadı.";
        translations["Connection and taskbar check"] = "Bağlantı ve görev çubuğu denetimi";
        translations["Check Codex, native taskbars and the notification area."] = "Codex'i, Windows görev çubuklarını ve bildirim alanını kontrol edin.";
        translations["Run diagnostics"] = "Tanılamayı çalıştır";
        translations["Tray-only mode is enabled."] = "Yalnızca bildirim alanı modu açık.";
        translations["Native widgets: {0}. Windows taskbars: {1}."] = "Görev çubuğu göstergeleri: {0}. Windows görev çubukları: {1}.";
        translations["Windows taskbars are unavailable. Wait for Explorer to finish starting."] =
            "Windows görev çubuklarına erişilemiyor. Dosya Gezgini'nin açılmasını bekleyin.";
        translations["The widget could not find room on a taskbar. Try Compact size or open the tray icon."] =
            "Görev çubuğunda göstergeye yer bulunamadı. Kompakt boyutu deneyin veya bildirim alanı simgesini açın.";
        translations["Notification area icon is available."] = "Bildirim alanı simgesi kullanılabilir.";
        translations["Notification area icon is unavailable."] = "Bildirim alanı simgesi kullanılamıyor.";
        translations["Display {0}"] = "Ekran {0}";
        translations["Display {0} (primary)"] = "Ekran {0} (birincil)";
        translations["Install or open Codex Desktop, or select a Codex executable in Connection settings."] =
            "Codex Desktop'ı yükleyin veya açın ya da Bağlantı ayarlarında bir Codex programı seçin.";
        translations["Check that you are signed in to Codex Desktop, then reconnect."] =
            "Codex Desktop'ta oturumunuzun açık olduğunu kontrol edin ve yeniden bağlanın.";
        translations["Open Codex Desktop and check that this account has quota information, then reconnect."] =
            "Codex Desktop'ı açın, bu hesabın kota bilgisine erişebildiğini kontrol edin ve yeniden bağlanın.";
        translations["Update Codex Desktop or select a supported Codex CLI, then reconnect."] =
            "Codex Desktop'ı güncelleyin veya desteklenen bir Codex CLI seçin. Ardından yeniden bağlanın.";
        translations["Open Codex Desktop and check your connection, then reconnect."] =
            "Codex Desktop'ı açın, bağlantınızı kontrol edin ve yeniden bağlanın.";
        translations["Open Codex Desktop or select a working Codex executable, then reconnect."] =
            "Codex Desktop'ı açın veya çalışan bir Codex programı seçin. Ardından yeniden bağlanın.";
    }
}
