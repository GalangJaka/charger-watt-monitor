# Charger Watt Monitor

Aplikasi desktop Windows super ringan untuk memantau berapa **Watt daya yang masuk dari charger** secara *real-time*, termasuk saat charger berfungsi sebagai sumber daya utama (**AC Passthrough** / baterai penuh 100%).

## Cara Menjalankan

1. Klik dua kali **`ChargerWattMonitor.exe`**.
2. Widget kecil berwarna gelap akan muncul di pojok kanan bawah layar (bisa digeser ke mana saja dengan klik & tahan).
3. Klik tombol **`_`** untuk menyembunyikannya ke *System Tray* (ikon watt di dekat jam Windows), dan klik ikon tray untuk memunculkannya kembali.
4. Klik **`Opsi`** (atau klik kanan ikon tray) untuk mengatur:
   - **Always on Top (Pin)**: Menjaga widget tetap di atas jendela lain.
   - **Tambah / Kurangi Daya Dasar**: Mengatur estimasi daya dasar motherboard/RAM/SSD/kipas secara manual.
   - **Kalibrasi Otomatis (saat baterai)**: Cabut charger sebentar, lalu pilih menu ini untuk mengukur komponen `Lainnya` secara otomatis dari sensor discharge baterai.

## Kenapa Tetap Terbaca Saat Baterai Penuh / AC Passthrough?

Sensor baterai bawaan Windows (`BatteryStatus`) hanya melaporkan arus yang keluar/masuk ke **baterai**—sehingga saat baterai sudah 100% dan laptop memakai daya charger langsung sebagai sumber utama, sensor baterai bernilai `0 W`.

Aplikasi ini menghitung keseimbangan daya total yang masuk ke laptop dengan menggabungkan sensor hardware secara langsung (tanpa perlu hak Administrator):

$$\text{Daya Charger (DC)} = \text{CPU (Intel RAPL)} + \text{GPU (NVIDIA NVML)} + \text{Lainnya (Board + Layar)} + \text{Netto Baterai}$$

- **CPU**: Dibaca langsung dari counter hardware `Energy Meter` (`RAPL_Package0_PKG`).
- **GPU**: Dibaca langsung dari `nvml.dll` (saat charger terlepas, GPU tidak dipolling agar bisa tidur hemat daya).
- **Lainnya**: Daya dasar komponen non-CPU/GPU + estimasi daya panel layar berdasarkan tingkat *brightness* saat ini.
- **Netto Baterai**: Positif (`+`) saat mengisi daya, `0 W` saat penuh/passthrough, dan negatif (`-`) jika beban melebihi charger sehingga baterai ikut membantu (*hybrid*).

## Kompilasi Ulang (Opsional)

Jika Anda memodifikasi `ChargerWattMonitor.cs`, jalankan `build.bat` untuk mengompilasi ulang `ChargerWattMonitor.exe` menggunakan compiler `.NET Framework` bawaan Windows.
