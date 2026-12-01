# 🚦 Simulasi VR: Petugas Lalu Lintas

![Unity](https://img.shields.io/badge/Unity-2022.3.62f3-000000?style=flat&logo=unity)
![MediaPipe](https://img.shields.io/badge/AI-MediaPipe_Gesture_Recognition-0097A7?style=flat)
![Platform](https://img.shields.io/badge/Platform-VR%20%2F%20Desktop-blueviolet?style=flat)
![Status](https://img.shields.io/badge/Status-In%20Development-yellow?style=flat)

**Simulasi VR: Petugas Lalu Lintas** adalah proyek simulasi berbasis Virtual Reality (VR) yang dikembangkan menggunakan **Unity 2022.3** dan terintegrasi dengan kecerdasan pengenalan isyarat tubuh menggunakan **MediaPipe**. Dalam simulasi ini, pengguna berperan sebagai petugas pengatur lalu lintas yang memberikan aba-aba secara langsung melalui gerakan tubuh/tangan untuk mengatur laju kendaraan di area persimpangan jalan.

---

## 🎯 Latar Belakang & Tujuan

Mengatur lalu lintas membutuhkan ketepatan membaca situasi jalan dan memberikan sinyal gerakan yang jelas kepada pengendara. Proyek ini bertujuan untuk:

- Menghadirkan **lingkungan simulasi 3D persimpangan jalan** yang imersif berbasis Virtual Reality.
- Memanfaatkan **Computer Vision (MediaPipe)** untuk mendeteksi pose dan isyarat tubuh petugas secara *real-time*.
- Menghubungkan perintah gestur pengguna dengan perilaku kendaraan di dalam simulasi Unity (seperti berhenti di depan zebra cross dan melaju kembali).

---

## ✨ Fitur Utama & Status Pengembangan

> **Catatan:** Repositori ini masih dalam tahap pengembangan aktif (*work in progress*). Beberapa aset dan fitur masih tersebar di beberapa *branch* pengembangan (`master`, `Mapping`, dan `fitur-spawn`).

### 1. Lingkungan Kota & Persimpangan 3D *(Tersedia di branch `Mapping` & `fitur-spawn`)*
- Area jalan 4 jalur lengkap dengan marka jalan putih, zebra cross, trotoar, area rumput, pepohonan, dan bangunan di sekitar persimpangan/pertigaan.
- Model karakter petugas (`Assets/Character/Standing Idle.fbx`).
- Scene pengembangan meliputi `SampleScene.unity`, `MyScene.unity`, `Nyoba.unity`, serta `MainScene.unity` (pada branch fitur).

### 2. Sistem Kendaraan & Simulasi Lalu Lintas *(Prototipe di branch `fitur-spawn`)*
- Berbagai prefab kendaraan 3D pada `Assets/Mobil/Prefabs/`: `Hatchback`, `Pickup`, `Police`, `Taxi`, `Towtruck`, `Truck`, `Van`, dan `VanBig`.
- Skrip `SpawnManual.cs` (`HatchbackSpawner`) untuk memunculkan kendaraan dan mengatur logika berhenti otomatis tepat sebelum garis zebra cross ketika sinyal berhenti aktif.
- Saat ini masih menggunakan kontrol *keyboard* sementara untuk pengujian sebelum integrasi penuh dengan sinyal MediaPipe.

### 3. Pengenalan Isyarat Tubuh dengan MediaPipe *(Dalam Tahap Integrasi)*
- Kamera menangkap gerakan tubuh/lengan pengguna menggunakan **MediaPipe** untuk mendeteksi *pose landmarks*.
- Isyarat petugas (seperti gestur **Berhenti** dan **Jalan**) diterjemahkan menjadi input perintah yang dikirim ke Unity untuk mengendalikan kendaraan di scene.

### 4. Dukungan Virtual Reality (VR/XR)
- Proyek telah mengaktifkan modul dasar VR & XR Unity (`com.unity.modules.vr` dan `com.unity.modules.xr`) sebagai fondasi pengalaman imersif bagi pengguna.

---

## 🛠️ Teknologi yang Digunakan

| Komponen | Teknologi / Versi |
| :--- | :--- |
| **Game Engine** | Unity `2022.3` (`2022.3.62f3`) |
| **Bahasa Pemrograman** | C# (Unity), Python (MediaPipe - modul AI) |
| **Deteksi Isyarat Tubuh** | MediaPipe (Pose / Gesture Recognition) |
| **Modul Unity** | VR, XR, Physics, Animation, Vehicles, UGUI, TextMeshPro (`3.0.7`), Visual Scripting (`1.9.4`) |

---

## 📁 Struktur Repositori

Berikut gambaran struktur folder utama proyek (`master` dan cabang pengembangan terkait):

```text
project_se_kel3/
├── Assets/
│   ├── Character/           # Model karakter 3D (Standing Idle.fbx)
│   ├── Materials/           # Material dasar & material lingkungan jalan/gedung (branch Mapping)
│   ├── Mobil/               # Model & prefab berbagai kendaraan (branch Mapping & fitur-spawn)
│   ├── Scenes/              # Scene Unity (SampleScene, MyScene, Nyoba, MainScene)
│   ├── Scripts/             # Skrip C# simulasi, mis. SpawnManual.cs (branch fitur-spawn)
│   └── Screenshots/         # Tangkapan layar progres pengembangan (branch fitur-spawn)
├── Packages/
│   └── manifest.json        # Daftar package & modul Unity yang digunakan
├── ProjectSettings/
│   └── ProjectVersion.txt   # Versi Unity Editor (2022.3.62f3)
└── README.md
```

---

## 🚀 Cara Menjalankan Proyek

### Prasyarat
- **Unity Hub** dengan **Unity Editor 2022.3** (direkomendasikan `2022.3.62f3`).
- **Git** untuk melakukan *clone* repositori.
- **Python 3.x & MediaPipe** *(diperlukan untuk menjalankan modul deteksi isyarat tubuh ketika sudah terintegrasi).*
- Perangkat VR / XR *(opsional, sesuai konfigurasi scene pengujian).*

### Langkah Setup
1. **Clone repositori ini:**
   ```bash
   git clone https://github.com/howhigare/project_se_kel3.git
   cd project_se_kel3
   ```
2. **Pilih branch yang ingin dijalankan (opsional):**
   - Branch `master` berisi basis proyek awal.
   - Branch `Mapping` atau `fitur-spawn` berisi aset peta jalan, kendaraan, dan prototipe skrip spawn kendaraan:
     ```bash
     git checkout fitur-spawn
     ```
3. **Buka di Unity:**
   - Buka **Unity Hub** → klik **Add** / **Open** → pilih folder `project_se_kel3`.
   - Pastikan versi Editor yang dipilih adalah **2022.3.62f3** (atau seri `2022.3` lainnya).
   - Tunggu proses *import assets* selesai, lalu buka salah satu scene di folder `Assets/Scenes/`.
4. **Jalankan Simulasi:**
   - Tekan tombol **Play** pada Unity Editor.
   - Khusus pada prototipe di branch `fitur-spawn` (`SpawnManual.cs`):
     - Tekan **`C`** untuk memunculkan kendaraan (*spawn*).
     - Tahan **`S`** untuk menahan/menghentikan kendaraan di depan zebra cross; lepaskan **`S`** agar kendaraan melaju kembali.

---

## 👥 Tim Pengembang (Kelompok 3)

Proyek ini dikembangkan oleh **Kelompok 3** sebagai bagian dari proyek mata kuliah **Software Engineering / AR-VR**.

Kontributor repositori:
- `vattamourgana`
- `Howhigare`
- `Al Sayyid Ahmad Syaamil Sahat Tambunan`
- `laVenight21`
- `Ayla Syafa Syahira`
- `Divmoon-13`

---

## 📄 Lisensi

Proyek ini bersifat publik untuk keperluan pembelajaran dan portofolio akademik. Silakan cantumkan kredit apabila menggunakan atau mengembangkan ulang bagian dari proyek ini.
