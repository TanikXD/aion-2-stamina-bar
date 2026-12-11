# 🟢 Aion 2 Dynamic Stamina & Dodge Overlay

![Platform](https://img.shields.io/badge/Platform-Windows-blue)
![Framework](https://img.shields.io/badge/.NET-10.0%20WPF-purple)
![Capture](https://img.shields.io/badge/Engine-Npcap%20Passive%20Sniffer-green)
![Languages](https://img.shields.io/badge/Languages-12%20Locales-orange)
![Safety](https://img.shields.io/badge/Anti--Cheat-Safe%20(No%20Memory%20Read)-brightgreen)

A lightweight, fast, and anti-cheat safe stamina overlay for **Aion 2**, inspired by *Enshrouded / Zelda* and the native Aion 2 UI — featuring exact server-side combat stance detection, real-time dodge counting, and recharge timers.

---

## ✨ Features

* **100% Passive Packet Sniffing (Npcap):** No DLL injection and no memory reading — completely external and undetectable.
* **Exact Combat Stance Detection (`Op=[21 8D]`):** Instantly detects entering and exiting combat using the official character combat state packet (synced with teleport scroll lockout). Zero false positives from heals, buffs, potions, pets, or gliding acceleration.
* **Smart Dodge Calculation (Peace vs. Combat ×2.5):** Dynamically adjusts stamina cost when entering combat, displaying remaining dodges (`×N`), recharge progress bar, and seconds timer until the next charge.
* **Two Display Styles:**
  * 🟢 **Stamina Ring** (default) with animated internal energy waves and a fading ghost trail on dodge.
  * ▬ **Straight Bar** (optional in Settings) styled after the native Aion 2 mana bar.
* **Combat Transition Waves:** Noticeable outward pulse when entering combat (`⚔`) and an inward emerald wave when returning to peace mode.
* **Full Customization (`⚙`):** Overall scale, independent Width/Height free transformation (with 1:1 text anti-distortion protection), opacity, color themes (Green, Cyan, Gold), auto-hide at 100%, or "Always Show" mode.
* **12 UI Languages:** English, Русский, 한국어, 繁體中文, 简体中文, 日本語, Deutsch, Français, Español, Türkçe, Polski, Português.

---

## ⌨️ Controls

| Action | Result |
| :--- | :--- |
| **`F9`** | Toggle click-through mode (locks/unlocks mouse interaction) |
| **Right-Click on Overlay** | Open Settings `⚙` (when unlocked via `F9`) |
| **Mouse Wheel** | Quick resize on hover (when unlocked via `F9`) |
| **System Tray Icon** | Toggle overlay visibility, `F9` lock, Settings, and Exit |

---

## 🚀 Getting Started

1. Install **[Npcap](https://npcap.com/)** (make sure to check *"Install Npcap in WinPcap API-compatible Mode"* during installation).
2. In **Aion 2** graphics settings, set screen mode to **Borderless Windowed**.
3. Download the latest `Aion2DpsOverlay.exe` from the **[Releases](https://github.com/TanikXD/aion-2-stamina-bar/releases)** page.
4. Run the program **as Administrator** (required by Npcap for network packet capture).

---

## 🛠 Build from Source

Requires **[.NET 10 SDK](https://dotnet.microsoft.com/download)**:

```powershell
git clone https://github.com/TanikXD/aion-2-stamina-bar.git
cd aion-2-stamina-bar/Aion2DpsOverlay
dotnet run
```

Publish as a standalone single-file `.exe`:
```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

---

## ⚠️ Disclaimer
This tool operates strictly as a passive read-only network packet monitor. It does not modify game files, inject DLLs, or read process memory. Use at your own risk in accordance with the publisher's Terms of Service.
