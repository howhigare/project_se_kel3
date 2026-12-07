#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
pose.py - Lapis isyarat tubuh (lapis Python)

Tugas lapis ini:
  1. Membaca gambar dari webcam.
  2. Menemukan titik-titik tubuh (bahu, siku, pergelangan) dengan MediaPipe Pose.
  3. Menggolongkan posisi kedua lengan ke salah satu dari 5 kelas isyarat.
  4. Menghitung keyakinan (confidence) dari data titik tubuh itu sendiri.
  5. Menstabilkan hasil (histeresis dua ambang + harus bertahan sekian detik)
     supaya keputusan tidak berkedip.
  6. Mengirim HASIL TAFSIRAN lewat UDP dalam bentuk JSON ke aplikasi penerima.

Yang dikirim HANYA empat nilai:
  gesture_id     : 0 = tidak ada isyarat, 1..5 = kelas isyarat
  confidence     : 0.0 .. 1.0
  body_detected  : true / false (tubuh bagian atas terlihat)
  timestamp      : waktu pengiriman (detik, epoch)

Gambar mentah TIDAK pernah dikirim dan TIDAK disimpan.
Lapis ini tidak tahu apa pun tentang aplikasi penerimanya; arti tiap isyarat
ditentukan di sisi penerima.

Kelas isyarat ("kanan" dan "kiri" = kanan dan kiri tubuh pengguna sendiri):
  1  right_arm_up      : lengan kanan lurus ke atas, lengan kiri turun
  2  right_arm_forward : lengan kanan lurus ke depan (ke arah webcam), lengan kiri turun
  3  left_arm_side     : lengan kiri lurus ke samping kiri, lengan kanan turun
  4  right_arm_side    : lengan kanan lurus ke samping kanan, lengan kiri turun
  5  both_arms_side    : kedua lengan lurus ke samping (huruf T)
  0  tidak ada isyarat : kedua lengan turun / posisi lain

Arah "ke depan" dinilai dari perkiraan kedalaman MediaPipe ditambah pemendekan lengan
di gambar, sehingga lebih peka terhadap posisi duduk dibanding arah atas dan samping.

Cara pakai:
  python pose.py                      # webcam 0, kirim ke 127.0.0.1:5065
  python pose.py --camera 1           # pakai webcam lain
  python pose.py --host 192.168.1.20  # kirim ke komputer lain di jaringan
  python pose.py --fast               # model lebih ringan untuk laptop lambat
  python pose.py --no-preview         # tanpa jendela pratinjau (hentikan dengan Ctrl+C)
  python pose.py --debug              # tampilkan nilai tiap lengan di terminal
  python pose.py --test               # uji logika penggolong tanpa webcam

Tips: duduk atau berdiri sekitar 1-2 meter dari webcam sampai bahu dan kedua siku
terlihat. Di jendela pratinjau: tekan Q atau Esc untuk berhenti.
"""

from __future__ import annotations

import argparse
import json
import math
import os
import socket
import sys
import time
import urllib.request
from dataclasses import dataclass
from typing import Optional

import numpy as np

# ---------------------------------------------------------------------------
# Definisi kelas isyarat
# ---------------------------------------------------------------------------

NONE_ID = 0

GESTURES = {
    1: ("right_arm_up", "Lengan kanan ke atas"),
    2: ("right_arm_forward", "Lengan kanan ke depan"),
    3: ("left_arm_side", "Lengan kiri ke samping"),
    4: ("right_arm_side", "Lengan kanan ke samping"),
    5: ("both_arms_side", "Kedua lengan ke samping"),
}

# Pola tiap kelas: (keadaan lengan kanan, keadaan lengan kiri)
TEMPLATES = {
    1: ("up", "down"),
    2: ("forward", "down"),
    3: ("down", "side"),
    4: ("side", "down"),
    5: ("side", "side"),
}

# Indeks titik tubuh MediaPipe Pose (kiri/kanan = sisi tubuh orang itu sendiri)
NOSE = 0
L_SHOULDER, R_SHOULDER = 11, 12
L_ELBOW, R_ELBOW = 13, 14
L_WRIST, R_WRIST = 15, 16

UPPER_BODY_CONNECTIONS = (
    (L_SHOULDER, R_SHOULDER),
    (R_SHOULDER, R_ELBOW), (R_ELBOW, R_WRIST),
    (L_SHOULDER, L_ELBOW), (L_ELBOW, L_WRIST),
)

MODEL_URLS = {
    "full": ("pose_landmarker_full.task",
             "https://storage.googleapis.com/mediapipe-models/pose_landmarker/"
             "pose_landmarker_full/float16/latest/pose_landmarker_full.task"),
    "lite": ("pose_landmarker_lite.task",
             "https://storage.googleapis.com/mediapipe-models/pose_landmarker/"
             "pose_landmarker_lite/float16/latest/pose_landmarker_lite.task"),
}

VISIBLE = 0.5      # batas minimum "titik ini terlihat"


# ---------------------------------------------------------------------------
# Geometri dasar
# ---------------------------------------------------------------------------

def _clamp01(v: float) -> float:
    return 0.0 if v < 0.0 else 1.0 if v > 1.0 else v


def _ramp(v: float, low: float, high: float) -> float:
    """0 di bawah 'low', 1 di atas 'high', linear di antaranya."""
    if high == low:
        return 1.0 if v >= high else 0.0
    return _clamp01((v - low) / (high - low))


def _angle_deg(a: np.ndarray, b: np.ndarray, c: np.ndarray) -> float:
    """Sudut di titik b (derajat) pada segitiga a-b-c. 180 = lurus."""
    v1, v2 = a - b, c - b
    n1, n2 = np.linalg.norm(v1), np.linalg.norm(v2)
    if n1 < 1e-9 or n2 < 1e-9:
        return 180.0
    cos = max(-1.0, min(1.0, float(np.dot(v1, v2) / (n1 * n2))))
    return math.degrees(math.acos(cos))


def _unit(v: np.ndarray) -> Optional[np.ndarray]:
    n = float(np.linalg.norm(v))
    return v / n if n > 1e-9 else None


# ---------------------------------------------------------------------------
# Penggolong isyarat
# ---------------------------------------------------------------------------

@dataclass
class ArmState:
    up: float
    side: float
    forward: float
    down: float


@dataclass
class BodyFeatures:
    right: ArmState
    left: ArmState
    presence: float          # seberapa jelas kedua bahu terlihat (0..1)


def arm_state(image_px: np.ndarray, vis: np.ndarray, world: Optional[np.ndarray],
              shoulder: int, elbow: int, wrist: int, outward: np.ndarray,
              shoulder_width_px: float) -> ArmState:
    """
    Menilai satu lengan: seberapa 'ke atas', 'ke samping', 'ke depan', atau 'turun'.
    image_px          : (33, 2) koordinat gambar dalam piksel, gambar TIDAK dicerminkan, sumbu y ke bawah
    vis               : (33,) nilai keterlihatan tiap titik
    world             : (33, 3) koordinat 3D dalam meter; z lebih kecil = lebih dekat ke webcam (boleh None)
    outward           : arah "keluar dari badan" untuk lengan ini di gambar
    shoulder_width_px : jarak kedua bahu di gambar, dipakai sebagai ukuran badan
    """
    wrist_visible = vis[wrist] >= VISIBLE
    elbow_visible = vis[elbow] >= VISIBLE

    # Kalau pergelangan keluar dari gambar (misalnya lengan diangkat tinggi),
    # pakai arah bahu -> siku sebagai gantinya.
    if wrist_visible:
        end = wrist
    elif elbow_visible:
        end = elbow
    else:
        return ArmState(up=0.0, side=0.0, forward=0.0, down=1.0)   # lengan tidak terlihat: anggap turun

    vec2d = image_px[end] - image_px[shoulder]
    direction = _unit(vec2d)
    if direction is None:
        direction = np.array([0.0, 1.0])

    cos_up = float(np.dot(direction, np.array([0.0, -1.0])))
    cos_out = float(np.dot(direction, outward))

    # Panjang lengan di gambar dibanding lebar bahu. Lengan lurus ke atas/samping tampak panjang,
    # lengan lurus ke depan tampak pendek karena mengarah ke webcam.
    ref = max(shoulder_width_px, 1.0) * (1.4 if end == wrist else 0.7)
    length_ratio = float(np.linalg.norm(vec2d)) / ref
    long_enough = _ramp(length_ratio, 0.45, 0.75)

    # Kelurusan siku (pakai 3D bila ada, karena lebih tahan terhadap sudut pandang)
    if wrist_visible and elbow_visible:
        pts = world if world is not None else np.hstack([image_px, np.zeros((len(image_px), 1))])
        straight = _ramp(_angle_deg(pts[shoulder], pts[elbow], pts[wrist]), 120.0, 160.0)
    else:
        straight = 0.8                                  # hanya siku terlihat: anggap cukup lurus

    confidence_vis = _ramp(float(vis[end]), VISIBLE, 0.9) * 0.5 + 0.5

    up = _ramp(cos_up, 0.75, 0.94) * straight * long_enough * confidence_vis
    side = _ramp(cos_out, 0.80, 0.95) * straight * long_enough * confidence_vis

    # Ke depan: butuh pergelangan terlihat. Gabungan arah 3D (bila ada) dan pemendekan di gambar.
    forward = 0.0
    if wrist_visible and elbow_visible:
        short = 1.0 - _ramp(length_ratio, 0.40, 0.70)
        if world is not None:
            v3 = _unit(world[wrist] - world[shoulder])
            toward_cam = _ramp(float(-v3[2]), 0.45, 0.80) if v3 is not None else 0.0
            forward_raw = 0.6 * toward_cam + 0.4 * short
        else:
            forward_raw = short
        # Lengan menekuk di depan badan tidak boleh dianggap "ke depan"
        forward = forward_raw * straight * confidence_vis

    # "Turun" = jelas tidak sedang diangkat ke atas, ke samping, maupun ke depan
    raised = max(_ramp(cos_up, 0.45, 0.75) * long_enough,
                 _ramp(cos_out, 0.50, 0.80) * long_enough,
                 forward)
    down = 1.0 - raised

    return ArmState(up=_clamp01(up), side=_clamp01(side), forward=_clamp01(forward),
                    down=_clamp01(down))


def compute_features(image_px: np.ndarray, vis: np.ndarray,
                     world: Optional[np.ndarray]) -> BodyFeatures:
    # Gambar tidak dicerminkan: sisi kanan tubuh orang tampak di sisi KIRI gambar
    sw = float(np.linalg.norm(image_px[L_SHOULDER] - image_px[R_SHOULDER]))
    right = arm_state(image_px, vis, world, R_SHOULDER, R_ELBOW, R_WRIST, np.array([-1.0, 0.0]), sw)
    left = arm_state(image_px, vis, world, L_SHOULDER, L_ELBOW, L_WRIST, np.array([1.0, 0.0]), sw)
    presence = _ramp(min(float(vis[L_SHOULDER]), float(vis[R_SHOULDER])), 0.4, 0.8)
    return BodyFeatures(right=right, left=left, presence=presence)


def class_scores(feat: BodyFeatures) -> dict[int, float]:
    """Skor tiap kelas = rata-rata geometris kecocokan lengan kanan dan kiri."""
    eps = 0.02
    scores: dict[int, float] = {}
    for cid, (want_r, want_l) in TEMPLATES.items():
        sr = getattr(feat.right, want_r)
        sl = getattr(feat.left, want_l)
        scores[cid] = _clamp01(math.sqrt(max(sr, eps) * max(sl, eps)))
    return scores


def class_confidences(scores: dict[int, float], presence: float) -> dict[int, float]:
    """
    Keyakinan tiap kelas = skor kelas x faktor selisih dengan kelas lain x kejelasan tubuh.
    Kalau dua kelas sama-sama cocok, keyakinan keduanya turun (sistem ragu).
    """
    conf: dict[int, float] = {}
    for cid, s in scores.items():
        best_other = max((v for k, v in scores.items() if k != cid), default=0.0)
        margin_factor = _clamp01(0.5 + (s - best_other) / 0.4)
        conf[cid] = _clamp01(s * margin_factor * _clamp01(presence))
    return conf


def best_class(conf: dict[int, float], min_conf: float = 0.3) -> tuple[int, float]:
    if not conf:
        return NONE_ID, 0.0
    cid = max(conf, key=conf.get)
    c = conf[cid]
    return (NONE_ID, c) if c < min_conf else (cid, c)


# ---------------------------------------------------------------------------
# Penstabil keputusan (histeresis)
# ---------------------------------------------------------------------------

@dataclass
class Stabilizer:
    """
    Aturan:
      - Pindah ke isyarat baru hanya jika keyakinannya >= enter_threshold
        dan bertahan selama switch_hold detik berturut-turut.
      - Isyarat yang sedang berlaku tetap dipertahankan selama keyakinannya >= stay_threshold.
      - Kalau isyarat yang berlaku tidak lagi didukung selama drop_hold detik, kembali ke 0.
    Dua ambang yang berbeda (enter > stay) mencegah keputusan berkedip di sekitar batas.
    """
    enter_threshold: float = 0.70
    stay_threshold: float = 0.50
    switch_hold: float = 0.30
    drop_hold: float = 0.50

    current: int = NONE_ID
    _candidate: int = NONE_ID
    _candidate_since: float = 0.0
    _weak_since: Optional[float] = None

    def update(self, conf: dict[int, float], detected: bool, now: float) -> int:
        if not detected:
            self._candidate = NONE_ID
            self._drop_if_weak(now)
            return self.current

        raw_id, raw_conf = best_class(conf)

        # 1. Apakah isyarat yang sedang berlaku masih didukung?
        if self.current != NONE_ID:
            if conf.get(self.current, 0.0) >= self.stay_threshold:
                self._weak_since = None
            else:
                self._drop_if_weak(now)

        # 2. Calon isyarat baru
        if raw_id != NONE_ID and raw_id != self.current and raw_conf >= self.enter_threshold:
            if raw_id != self._candidate:
                self._candidate = raw_id
                self._candidate_since = now
            elif now - self._candidate_since >= self.switch_hold:
                self.current = raw_id
                self._candidate = NONE_ID
                self._weak_since = None
        else:
            self._candidate = NONE_ID

        return self.current

    def _drop_if_weak(self, now: float) -> None:
        if self.current == NONE_ID:
            return
        if self._weak_since is None:
            self._weak_since = now
        elif now - self._weak_since >= self.drop_hold:
            self.current = NONE_ID
            self._weak_since = None


# ---------------------------------------------------------------------------
# Pendeteksi tubuh (mendukung API MediaPipe lama dan baru)
# ---------------------------------------------------------------------------

@dataclass
class PoseResult:
    image_px: np.ndarray            # (33, 2)
    vis: np.ndarray                 # (33,)
    world: Optional[np.ndarray]     # (33, 3) atau None


def _vis_value(p) -> float:
    v = getattr(p, "visibility", None)
    return 1.0 if v is None else float(v)


class PoseDetector:
    """Memakai mp.solutions.pose bila ada; kalau tidak, memakai PoseLandmarker (Tasks API)."""

    def __init__(self, fast: bool = False, model_path: Optional[str] = None):
        import mediapipe as mp  # impor di sini supaya mode --test tidak butuh mediapipe

        self._mp = mp
        self.backend = ""
        self._t0 = time.monotonic()
        self._last_ts_ms = -1

        if hasattr(mp, "solutions") and hasattr(mp.solutions, "pose"):
            self.backend = "solutions"
            self._pose = mp.solutions.pose.Pose(
                static_image_mode=False,
                model_complexity=0 if fast else 1,
                min_detection_confidence=0.6,
                min_tracking_confidence=0.5,
            )
        else:
            from mediapipe.tasks.python import BaseOptions, vision

            file_name, url = MODEL_URLS["lite" if fast else "full"]
            path = model_path or os.path.join(os.path.dirname(os.path.abspath(__file__)), file_name)
            _ensure_model(path, url)
            self.backend = "tasks"
            options = vision.PoseLandmarkerOptions(
                base_options=BaseOptions(model_asset_path=path),
                running_mode=vision.RunningMode.VIDEO,
                num_poses=1,
                min_pose_detection_confidence=0.6,
                min_pose_presence_confidence=0.5,
                min_tracking_confidence=0.5,
                output_segmentation_masks=False,
            )
            self._landmarker = vision.PoseLandmarker.create_from_options(options)

    def detect(self, rgb: np.ndarray) -> Optional[PoseResult]:
        h, w = rgb.shape[:2]

        if self.backend == "solutions":
            res = self._pose.process(rgb)
            if not res.pose_landmarks:
                return None
            lm = res.pose_landmarks.landmark
            wl = res.pose_world_landmarks.landmark if res.pose_world_landmarks else None
        else:
            ts = int((time.monotonic() - self._t0) * 1000)
            if ts <= self._last_ts_ms:            # stempel waktu harus selalu naik
                ts = self._last_ts_ms + 1
            self._last_ts_ms = ts
            image = self._mp.Image(image_format=self._mp.ImageFormat.SRGB, data=rgb)
            res = self._landmarker.detect_for_video(image, ts)
            if not res.pose_landmarks:
                return None
            lm = res.pose_landmarks[0]
            wl = res.pose_world_landmarks[0] if res.pose_world_landmarks else None

        image_px = np.array([[p.x * w, p.y * h] for p in lm], dtype=float)
        vis = np.array([_vis_value(p) for p in lm], dtype=float)
        world = np.array([[p.x, p.y, p.z] for p in wl], dtype=float) if wl is not None else None
        if image_px.shape[0] < 17 or (world is not None and world.shape[0] != image_px.shape[0]):
            return None
        return PoseResult(image_px=image_px, vis=vis, world=world)

    def close(self) -> None:
        try:
            if self.backend == "solutions":
                self._pose.close()
            else:
                self._landmarker.close()
        except Exception:
            pass


def _ensure_model(path: str, url: str) -> None:
    if os.path.isfile(path) and os.path.getsize(path) > 0:
        return
    print(f"[pose] Model tubuh belum ada. Mengunduh ke: {path}")
    tmp = path + ".part"
    try:
        urllib.request.urlretrieve(url, tmp)
        os.replace(tmp, path)
        print("[pose] Model berhasil diunduh.")
    except Exception as exc:
        if os.path.exists(tmp):
            os.remove(tmp)
        raise SystemExit(
            "[pose] Gagal mengunduh model tubuh.\n"
            f"       Unduh manual dari:\n       {url}\n"
            f"       lalu simpan sebagai: {path}\n"
            f"       (detail: {exc})"
        )


# ---------------------------------------------------------------------------
# Pengirim UDP
# ---------------------------------------------------------------------------

class UdpSender:
    def __init__(self, host: str, port: int):
        self.addr = (host, port)
        self.sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        self._warned = False

    def send(self, gesture_id: int, confidence: float, body_detected: bool) -> None:
        payload = {
            "gesture_id": int(gesture_id),
            "confidence": round(float(confidence), 3),
            "body_detected": bool(body_detected),
            "timestamp": round(time.time(), 3),
        }
        try:
            self.sock.sendto(json.dumps(payload).encode("utf-8"), self.addr)
        except OSError as exc:
            # Penerima belum jalan atau jaringan bermasalah: jangan hentikan program
            if not self._warned:
                print(f"[pose] Peringatan: gagal mengirim ke {self.addr}: {exc}")
                self._warned = True

    def close(self) -> None:
        try:
            self.sock.close()
        except OSError:
            pass


# ---------------------------------------------------------------------------
# Tampilan pratinjau (hanya di jendela lokal, tidak dikirim)
# ---------------------------------------------------------------------------

PURPLE_BGR = (216, 107, 122)   # 7A6BD8


def draw_overlay(cv2, frame, pose: Optional[PoseResult], mirrored: bool, stable_id: int,
                 stable_conf: float, raw_id: int, raw_conf: float, fps: float, target: str) -> None:
    h, w = frame.shape[:2]

    if pose is not None:
        pts = pose.image_px.copy()
        if mirrored:
            pts[:, 0] = w - pts[:, 0]
        pts = pts.astype(int)
        for a, b in UPPER_BODY_CONNECTIONS:
            if pose.vis[a] >= VISIBLE and pose.vis[b] >= VISIBLE:
                cv2.line(frame, tuple(pts[a]), tuple(pts[b]), (255, 255, 255), 3, cv2.LINE_AA)
        for i in (L_SHOULDER, R_SHOULDER, L_ELBOW, R_ELBOW, L_WRIST, R_WRIST):
            if pose.vis[i] >= VISIBLE:
                cv2.circle(frame, tuple(pts[i]), 7, PURPLE_BGR, -1, cv2.LINE_AA)

    cv2.rectangle(frame, (0, 0), (w, 92), (30, 30, 30), -1)
    if stable_id != NONE_ID:
        title, color = f"{stable_id}. {GESTURES[stable_id][1]}", (120, 230, 120)
    elif pose is None:
        title, color = "Tubuh tidak terlihat", (90, 90, 230)
    else:
        title, color = "Tidak ada isyarat", (200, 200, 200)
    cv2.putText(frame, title, (12, 34), cv2.FONT_HERSHEY_SIMPLEX, 0.9, color, 2, cv2.LINE_AA)

    bar_w = int((w - 24) * _clamp01(stable_conf if stable_id else raw_conf))
    cv2.rectangle(frame, (12, 48), (w - 12, 62), (80, 80, 80), -1)
    cv2.rectangle(frame, (12, 48), (12 + bar_w, 62), PURPLE_BGR, -1)

    raw_txt = f"{GESTURES[raw_id][0]} {raw_conf:.2f}" if raw_id else f"none {raw_conf:.2f}"
    info = f"keyakinan {stable_conf:.2f} | mentah: {raw_txt} | {fps:4.1f} fps | -> {target}"
    cv2.putText(frame, info, (12, 82), cv2.FONT_HERSHEY_SIMPLEX, 0.45, (220, 220, 220), 1, cv2.LINE_AA)
    cv2.putText(frame, "Q / Esc: keluar", (12, h - 12), cv2.FONT_HERSHEY_SIMPLEX, 0.45,
                (220, 220, 220), 1, cv2.LINE_AA)


# ---------------------------------------------------------------------------
# Webcam
# ---------------------------------------------------------------------------

def open_camera(cv2, index: int, width: int, height: int):
    backends = [cv2.CAP_DSHOW] if sys.platform.startswith("win") else []
    backends.append(cv2.CAP_ANY)
    for be in backends:
        cap = cv2.VideoCapture(index, be)
        if cap is not None and cap.isOpened():
            cap.set(cv2.CAP_PROP_FRAME_WIDTH, width)
            cap.set(cv2.CAP_PROP_FRAME_HEIGHT, height)
            ok, _ = cap.read()
            if ok:
                return cap
            cap.release()
    return None


# ---------------------------------------------------------------------------
# Program utama
# ---------------------------------------------------------------------------

def _smooth_arm(prev: Optional[ArmState], cur: ArmState, alpha: float) -> ArmState:
    if prev is None:
        return cur
    return ArmState(up=alpha * cur.up + (1 - alpha) * prev.up,
                    side=alpha * cur.side + (1 - alpha) * prev.side,
                    forward=alpha * cur.forward + (1 - alpha) * prev.forward,
                    down=alpha * cur.down + (1 - alpha) * prev.down)


def run(args) -> int:
    try:
        import cv2
    except ImportError:
        print("[pose] OpenCV belum terpasang. Jalankan: pip install -r requirements.txt")
        return 1
    try:
        detector = PoseDetector(fast=args.fast, model_path=args.model)
    except ImportError:
        print("[pose] MediaPipe belum terpasang. Jalankan: pip install -r requirements.txt")
        return 1

    cap = open_camera(cv2, args.camera, args.width, args.height)
    if cap is None:
        print(f"[pose] Webcam {args.camera} tidak bisa dibuka. "
              "Tutup aplikasi lain yang memakai webcam, atau coba --camera 1.")
        detector.close()
        return 1

    sender = UdpSender(args.host, args.port)
    stab = Stabilizer(enter_threshold=args.enter, stay_threshold=args.stay,
                      switch_hold=args.switch_hold, drop_hold=args.drop_hold)
    target = f"{args.host}:{args.port}"
    mirrored = not args.no_mirror

    print(f"[pose] Backend MediaPipe: {detector.backend}")
    print(f"[pose] Mengirim ke {target} (UDP/JSON). Gambar tidak dikirim.")
    print("[pose] Kelas isyarat: " + ", ".join(f"{k}={v[0]}" for k, v in GESTURES.items()))

    sm_right: Optional[ArmState] = None
    sm_left: Optional[ArmState] = None
    fail_reads = 0
    fps = 0.0
    t_prev = time.monotonic()
    last_debug = 0.0
    window = "Lapis isyarat - pose.py"
    stable_id = NONE_ID

    try:
        while True:
            ok, frame = cap.read()
            if not ok:
                fail_reads += 1
                sender.send(NONE_ID, 0.0, False)
                if fail_reads >= 30:
                    print("[pose] Gambar webcam tidak terbaca, mencoba membuka ulang...")
                    cap.release()
                    time.sleep(0.5)
                    cap = open_camera(cv2, args.camera, args.width, args.height)
                    if cap is None:
                        print("[pose] Webcam tidak bisa dibuka ulang. Program berhenti.")
                        return 1
                    fail_reads = 0
                time.sleep(0.01)
                continue
            fail_reads = 0

            # Deteksi memakai gambar asli (tidak dicerminkan) supaya kiri/kanan tubuh benar
            rgb = cv2.cvtColor(frame, cv2.COLOR_BGR2RGB)
            now = time.monotonic()
            pose = detector.detect(rgb)

            raw_id, raw_conf, stable_conf = NONE_ID, 0.0, 0.0
            detected = False
            if pose is not None:
                feat = compute_features(pose.image_px, pose.vis, pose.world)
                detected = feat.presence > 0.0
            if detected:
                sm_right = _smooth_arm(sm_right, feat.right, args.smooth)
                sm_left = _smooth_arm(sm_left, feat.left, args.smooth)
                feat_s = BodyFeatures(right=sm_right, left=sm_left, presence=feat.presence)

                conf = class_confidences(class_scores(feat_s), feat_s.presence)
                raw_id, raw_conf = best_class(conf)
                stable_id = stab.update(conf, True, now)
                stable_conf = conf.get(stable_id, 0.0) if stable_id else raw_conf

                if args.debug and now - last_debug > 0.5:
                    last_debug = now
                    r, l = sm_right, sm_left
                    conf_txt = " ".join(f"{k}:{v:.2f}" for k, v in conf.items())
                    print(f"[debug] KANAN atas={r.up:.2f} samping={r.side:.2f} depan={r.forward:.2f} "
                          f"turun={r.down:.2f} | KIRI atas={l.up:.2f} samping={l.side:.2f} "
                          f"depan={l.forward:.2f} turun={l.down:.2f} | "
                          f"bahu={feat_s.presence:.2f} | {conf_txt} | stabil={stable_id}")
            else:
                sm_right = sm_left = None
                stable_id = stab.update({}, False, now)

            sender.send(stable_id, stable_conf, detected)

            dt = now - t_prev
            t_prev = now
            if dt > 0:
                fps = 0.9 * fps + 0.1 * (1.0 / dt) if fps else 1.0 / dt

            if not args.no_preview:
                view = cv2.flip(frame, 1) if mirrored else frame
                draw_overlay(cv2, view, pose if detected else None, mirrored, stable_id,
                             stable_conf, raw_id, raw_conf, fps, target)
                cv2.imshow(window, view)
                key = cv2.waitKey(1) & 0xFF
                if key in (ord("q"), ord("Q"), 27):
                    break
                try:
                    if cv2.getWindowProperty(window, cv2.WND_PROP_VISIBLE) < 1:
                        break                  # jendela ditutup dengan tombol X
                except cv2.error:
                    break
    except KeyboardInterrupt:
        pass
    finally:
        for _ in range(3):                     # beri tahu penerima bahwa tubuh tidak lagi terbaca
            sender.send(NONE_ID, 0.0, False)
        sender.close()
        cap.release()
        detector.close()
        if not args.no_preview:
            cv2.destroyAllWindows()
        print("[pose] Selesai.")
    return 0


# ---------------------------------------------------------------------------
# Uji logika tanpa webcam
# ---------------------------------------------------------------------------

def _synthetic_pose(right: str, left: str, wrist_out_of_frame: bool = False):
    """
    Membuat 33 titik tubuh buatan (gambar tidak dicerminkan, 640x480).
    right/left: 'up', 'side', 'forward', 'down', 'bent' (siku menekuk di depan badan)
    """
    px = np.zeros((33, 2), dtype=float)
    depth = np.zeros(33, dtype=float)
    vis = np.full(33, 0.95)
    px[NOSE] = (320, 140)
    px[R_SHOULDER] = (260, 230)      # kanan tubuh tampak di kiri gambar
    px[L_SHOULDER] = (380, 230)
    arm = 80.0

    def place(sh, el, wr, out_x, state):
        s = px[sh]
        if state == "up":
            px[el] = s + (0, -arm)
            px[wr] = s + (0, -2 * arm)
        elif state == "side":
            px[el] = s + (out_x * arm, 0)
            px[wr] = s + (out_x * 2 * arm, 0)
        elif state == "down":
            px[el] = s + (out_x * 10, arm)
            px[wr] = s + (out_x * 15, 2 * arm)
        elif state == "forward":                # mengarah ke webcam: tampak pendek di gambar
            px[el] = s + (-out_x * 8, 12)
            px[wr] = s + (-out_x * 15, 22)
            depth[el] = -0.28
            depth[wr] = -0.55
        elif state == "bent":
            px[el] = s + (out_x * 20, arm)
            px[wr] = s + (-out_x * 40, arm * 0.6)
            depth[wr] = -0.15

    place(R_SHOULDER, R_ELBOW, R_WRIST, -1.0, right)
    place(L_SHOULDER, L_ELBOW, L_WRIST, 1.0, left)
    if wrist_out_of_frame:
        vis[R_WRIST] = 0.1
        vis[L_WRIST] = 0.1
    world = np.hstack([px / 400.0, depth[:, None]])
    return px, vis, world


def self_test() -> int:
    cases = [
        ("kanan atas", ("up", "down"), False, 1),
        ("kanan atas, pergelangan keluar gambar", ("up", "down"), True, 1),
        ("kanan depan", ("forward", "down"), False, 2),
        ("kiri samping", ("down", "side"), False, 3),
        ("kanan samping", ("side", "down"), False, 4),
        ("kedua samping (T)", ("side", "side"), False, 5),
        ("kedua turun (diam)", ("down", "down"), False, NONE_ID),
        ("siku menekuk di depan badan", ("bent", "bent"), False, NONE_ID),
        ("kiri atas saja (bukan kelas)", ("down", "up"), False, NONE_ID),
        ("kedua atas (bukan kelas)", ("up", "up"), False, NONE_ID),
        ("kiri depan saja (bukan kelas)", ("down", "forward"), False, NONE_ID),
    ]
    enter = Stabilizer().enter_threshold
    failed = 0
    for name, (r, l), out, expected in cases:
        px, vis, world = _synthetic_pose(r, l, out)
        feat = compute_features(px, vis, world)
        conf = class_confidences(class_scores(feat), feat.presence)
        cid, c = best_class(conf)
        ok = (cid == expected and c >= enter) if expected != NONE_ID else (c < enter)
        failed += 0 if ok else 1
        print(f"{'OK ' if ok else 'GAGAL'} {name:38s} -> kelas {cid} keyakinan {c:.2f}")

    # Uji: kiri/kanan tidak boleh tertukar, dan "samping" tidak terbaca sebagai "depan"
    px, vis, world = _synthetic_pose("side", "down")
    f = compute_features(px, vis, world)
    ok = f.right.side > 0.9 and f.left.side < 0.1 and f.right.forward < 0.2
    failed += 0 if ok else 1
    print(f"{'OK ' if ok else 'GAGAL'} kiri/kanan tubuh tidak tertukar")

    # Uji penstabil
    s = Stabilizer()
    t, seq = 0.0, []
    strong = {1: 0.9, 2: 0.1, 3: 0.1, 4: 0.1, 5: 0.1}
    for _ in range(20):
        seq.append(s.update(strong, True, t)); t += 0.1
    accepted_after = seq.index(1) * 0.1 if 1 in seq else None
    ok1 = accepted_after is not None and 0.25 <= accepted_after <= 0.45
    flick = []
    for i in range(10):
        c1 = 0.56 if i % 2 == 0 else 0.52
        flick.append(s.update({1: c1, 2: 0.1, 3: 0.1, 4: 0.1, 5: 0.1}, True, t)); t += 0.1
    ok2 = all(v == 1 for v in flick)
    lost = []
    for _ in range(10):
        lost.append(s.update({}, False, t)); t += 0.1
    ok3 = lost[0] == 1 and lost[-1] == NONE_ID
    for name, ok in (("penstabil: menunggu sebelum menerima", ok1),
                     ("penstabil: tidak berkedip di sekitar batas", ok2),
                     ("penstabil: kembali ke 0 saat tubuh hilang", ok3)):
        failed += 0 if ok else 1
        print(f"{'OK ' if ok else 'GAGAL'} {name}")

    print("\nSemua uji lolos." if failed == 0 else f"\n{failed} uji gagal.")
    return 0 if failed == 0 else 1


# ---------------------------------------------------------------------------

def parse_args(argv=None):
    p = argparse.ArgumentParser(description="Lapis isyarat tubuh: MediaPipe Pose -> UDP/JSON")
    p.add_argument("--host", default="127.0.0.1", help="alamat penerima (default 127.0.0.1)")
    p.add_argument("--port", type=int, default=5065, help="port UDP penerima (default 5065)")
    p.add_argument("--camera", type=int, default=0, help="nomor webcam (default 0)")
    p.add_argument("--width", type=int, default=640)
    p.add_argument("--height", type=int, default=480)
    p.add_argument("--model", default=None, help="lokasi file model .task (hanya untuk API baru)")
    p.add_argument("--fast", action="store_true", help="model lebih ringan (untuk laptop lambat)")
    p.add_argument("--no-preview", action="store_true", help="tanpa jendela pratinjau")
    p.add_argument("--no-mirror", action="store_true", help="jangan tampilkan pratinjau seperti cermin")
    p.add_argument("--debug", action="store_true", help="cetak nilai tiap lengan ke terminal")
    p.add_argument("--test", action="store_true", help="uji logika penggolong tanpa webcam")
    p.add_argument("--enter", type=float, default=0.70, help="ambang masuk isyarat baru")
    p.add_argument("--stay", type=float, default=0.50, help="ambang bertahan isyarat aktif")
    p.add_argument("--switch-hold", type=float, default=0.30, help="detik bertahan sebelum pindah")
    p.add_argument("--drop-hold", type=float, default=0.50, help="detik lemah sebelum dilepas")
    p.add_argument("--smooth", type=float, default=0.5, help="penghalusan 0..1 (kecil = lebih halus)")
    args = p.parse_args(argv)

    if not (0.0 < args.stay < args.enter <= 1.0):
        p.error("syarat ambang: 0 < --stay < --enter <= 1")
    if not (0.0 < args.smooth <= 1.0):
        p.error("--smooth harus di antara 0 dan 1")
    if not (1 <= args.port <= 65535):
        p.error("--port harus 1..65535")
    return args


def main(argv=None) -> int:
    args = parse_args(argv)
    return self_test() if args.test else run(args)


if __name__ == "__main__":
    sys.exit(main())