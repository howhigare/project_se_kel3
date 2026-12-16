# Simulasi VR: Petugas Lalu Lintas

![Unity](https://img.shields.io/badge/Unity-2022.3-000000?style=flat&logo=unity)
![MediaPipe](https://img.shields.io/badge/Pose%20Tracking-MediaPipe-0097A7?style=flat)
![Status](https://img.shields.io/badge/Status-Completed-brightgreen?style=flat)

**Simulasi VR: Petugas Lalu Lintas** adalah proyek akhir berbasis Unity yang menempatkan pengguna sebagai petugas lalu lintas di persimpangan jalan. Sistem mendeteksi isyarat lengan melalui webcam menggunakan Python dan MediaPipe, lalu mengirimkan hasil deteksi ke Unity untuk mengatur arus kendaraan.

## Tujuan

Proyek ini dibuat untuk menghadirkan simulasi interaktif yang membantu pengguna memahami pengaturan arus lalu lintas dan risiko yang dapat muncul ketika kendaraan bergerak bersamaan di persimpangan.

## Fitur

- Lingkungan persimpangan 3D dengan mode simulasi petugas.
- Deteksi pose dan lima kelas isyarat lengan menggunakan MediaPipe.
- Pengiriman hasil pengenalan dari Python ke Unity melalui UDP lokal.
- Kendaraan mengikuti rute dan bereaksi terhadap arahan lalu lintas.
- Antrean, pengereman, klakson, dan respons tabrakan dalam simulasi.
- Panel informasi dan pencatatan hasil sesi.
- Kontrol alternatif dapat digunakan bila disediakan atau diaktifkan pada build.

## Teknologi

- Unity 2022.3
- Python 3.10 atau 3.11 (64-bit)
- MediaPipe
- OpenCV
- NumPy
- Webcam
- UDP lokal (`127.0.0.1`, port `5065`)

## Menjalankan dari source

### 1. Persiapan Unity

1. Clone repositori:

   ```bash
   git clone https://github.com/howhigare/project_se_kel3.git
   ```

2. Buka folder project melalui Unity Hub menggunakan Unity Editor versi 2022.3.
3. Buka scene utama dari project.
4. Pastikan komponen Unity dan paket yang dibutuhkan telah selesai diimpor.

### 2. Persiapan Python dan MediaPipe

1. Instal Python 3.10 atau 3.11 64-bit. Pada Windows, centang **Add Python.exe to PATH** saat instalasi.
2. Buka terminal pada folder yang berisi script `pose.py`.
3. Buat dan aktifkan virtual environment:

   ```bash
   python -m venv .venv
   ```

   Windows PowerShell:

   ```powershell
   .\.venv\Scripts\Activate.ps1
   ```

   macOS/Linux:

   ```bash
   source .venv/bin/activate
   ```

4. Pasang dependency yang digunakan script:

   ```bash
   python -m pip install --upgrade pip
   pip install -r requirements.txt
   ```

   `requirements.txt` setidaknya perlu berisi:

   ```text
   mediapipe
   opencv-python
   numpy
   ```

5. Izinkan akses webcam pada pengaturan privasi sistem operasi. Pastikan kamera tidak sedang dipakai aplikasi lain.
6. Jalankan pose tracking:

   ```bash
   python pose.py
   ```

   Saat pertama dijalankan, script mungkin perlu mengunduh model MediaPipe; koneksi internet dibutuhkan untuk proses tersebut.

### 3. Jalankan Unity

Setelah `pose.py` berjalan dan webcam aktif, jalankan project dari Unity Editor. Pastikan Python mengirim data ke `127.0.0.1` port `5065` dan penerima Unity menggunakan port yang sama. Kedua proses harus berjalan pada komputer yang sama.

## Membuat build Windows

1. Buka scene utama di Unity.
2. Buka **File → Build Settings** (atau **Build Profiles** pada versi Unity yang menggunakannya).
3. Pilih **PC, Mac & Linux Standalone**, target **Windows**, arsitektur **x86_64**, lalu pastikan scene utama tercantum dalam daftar scene build.
4. Klik **Build** dan pilih folder keluaran.
5. Uji file `.exe` di komputer pengembang. Saat membagikan hasil build, sertakan seluruh folder dan file pendamping hasil build—jangan hanya mengirim `.exe`.

Untuk penggunaan yang memerlukan deteksi pose, penguji tetap perlu menjalankan `pose.py` dan memasang dependency Python, kecuali script tersebut telah dikemas menjadi aplikasi mandiri.

## Isyarat yang dikenali

| ID | Isyarat |
|---:|---|
| 1 | Lengan kanan ke atas |
| 2 | Lengan kanan ke depan |
| 3 | Lengan kiri ke samping |
| 4 | Lengan kanan ke samping |
| 5 | Kedua lengan ke samping |

Untuk hasil terbaik, posisikan tubuh bagian atas dan kedua lengan agar terlihat jelas oleh webcam, dengan pencahayaan yang cukup.

## Pemecahan masalah singkat

- **Webcam tidak terbuka:** periksa izin kamera dan tutup aplikasi lain yang sedang menggunakannya.
- **Module tidak ditemukan:** aktifkan virtual environment lalu jalankan `pip install -r requirements.txt`.
- **Unity tidak menerima isyarat:** pastikan `pose.py` berjalan, kedua sisi memakai port `5065`, dan alamat tujuan Python adalah `127.0.0.1`.
- **Model pose belum tersedia:** jalankan script dengan koneksi internet agar model dapat diunduh.

## Tim

Dikembangkan oleh **Kelompok 3**, Program Studi S1 Informatika, Fakultas Ilmu Komputer, Universitas Pembangunan Nasional “Veteran” Jakarta.
