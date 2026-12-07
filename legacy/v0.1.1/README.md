# Kesila Codex Monitor · v0.1.1 alpha

Windows 11 için kişisel, salt okunur Codex kota göstergesi. Resmi OpenAI ürünü değildir.

## Kurulum

1. ZIP'i kalıcı bir klasöre çıkartın (ör. `C:\Tools\KesilaCodexMonitor`).
2. Python 3.11+ (64-bit) ve Codex CLI kurulu olmalı. PowerShell'de `codex --version` ve `codex login status` ile kontrol edin. Gerekirse `codex login` ile kendi ChatGPT hesabınıza giriş yapın. Masaüstü Codex uygulamasının tek başına CLI'ı PATH'e eklediği varsayılmaz.
3. `setup.cmd` çalıştırın. Bu komut yerel sanal ortam oluşturur, PySide6 yükler ve widget'ı başlatır. Sonraki açılışlar için `start.cmd` kullanın.
4. Widget'a tıklayın. Sağ tık menüsü ile yenileyebilir, taskbar konumunu ayarlayabilir, taskbar üstü moda geçebilir veya çıkabilirsiniz. Sistem tepsisi simgesi de aynı paneli açar.

CLI bulunamazsa PowerShell'de `Get-Command codex -All` ile konumunu bulun. Gerekirse mevcut oturumda `$env:CODEX_MONITOR_CLI = 'C:\path\to\codex.exe'` ayarlayıp `./start.cmd` çalıştırın. npm shim kullanımı desteklenmeye çalışılır; çalışmazsa gerçek `codex.exe` yolunu belirtin.

## Demo

Gerçek uygulamadan sağ tık > Exit ile çıkın. `demo.cmd` çalıştırın. Bu modda %74 / %38 değerleri yalnızca görsel test içindir; gerçek hesaba erişilmez. Panel açıkça DEMO yazar. Tek örnek kilidi nedeniyle aynı anda iki mod çalıştırılmaz.

## Özellikler

- Taskbar üzerinde 5H / 7D kalan yüzde ve iki progress bar.
- Tıklanınca açılan, animasyonlu cam görünümlü panel, reset sayacı ve son güncelleme.
- 60 saniyede bir gerçek kota okuması; manuel refresh.
- Hata halinde eski değerlerin soluk gösterimi ve STALE uyarısı; veri yoksa çizgi.
- Konum ayarı, tray simgesi, tek örnek çalıştırma.
- Yalnızca yerel Codex CLI `app-server` süreci üzerinden JSONL `initialize`, `initialized`, `account/rateLimits/read`. Token dosyası doğrudan okunmaz; özel HTTP uç noktası kullanılmaz; herhangi bir model isteği veya reset tüketimi yapılmaz.
- `windowDurationMins` 300 ve 10080 olduğunda eşleştirme yapılır. Farklı pencere süreleri yanlış etiketlenmez.

## Bilinen sınırlamalar

- Alpha kaynak kodudur; Windows'ta derlenmiş/packaged EXE değildir. Bu ortamda Windows GUI ve gerçek Codex hesabı ile uçtan uca test edilmedi.
- Windows 11 üçüncü taraf taskbar içine özel widget eklemek için desteklenen genel bir API sağlamaz. Bu sürüm Explorer'ı değiştirmeyen, birincil taskbar'a hizalanan topmost overlay kullanır. Taskbar yerini rezerve etmez; çok fazla sabitlenmiş uygulama varsa offset veya above-taskbar modunu kullanın. Özel taskbar modları, ölçekleme, fullscreen ve auto-hide davranışları ayrıca test gerektirir.
- Liquid Glass, şu an Qt ile çizilen yarı saydam yüzey, degrade, kenar ve fade animasyonudur. Gerçek arka plan blur/refraction uygulanmadı.
- Otomatik Windows açılışı, ikinci monitör, EXE paketleme ve erişilebilirlik refinements sonraki aşamadır.
- Polling kullanılır; push event aboneliği yoktur.

## Testler

`python -m unittest discover -s tests -v` ve `python -m py_compile quota.py monitor.py`. 5 test: kota dönüşümü, pencere sırası, bucket seçimi, eksik/geçersiz veri, sahte sunucuyla RPC handshake. Windows gerçek hesap testi bu testlere dahil değildir.

## Codex ile devam

`CODEX_HANDOFF.md` dosyasındaki prompt, Windows'ta doğrulama ve sonraki iyileştirmeler için kullanılabilir.

## v0.1.1 troubleshooting
Exit the old instance from the system tray first. Run `debug.cmd --demo` from CMD to see startup errors and taskbar coordinates. Run `debug-demo-above.cmd` to test a visible above-taskbar position without a Codex account. Close the instance from its tray menu before launching another. Native topmost reassertion and position fallbacks are included but have not been tested on Windows.
