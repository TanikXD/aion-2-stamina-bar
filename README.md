# 🟢 Aion 2 Dynamic Stamina & Dodge Overlay

![Platform](https://img.shields.io/badge/Platform-Windows-blue)
![Framework](https://img.shields.io/badge/.NET-10.0%20WPF-purple)
![Capture](https://img.shields.io/badge/Engine-Npcap%20Passive%20Sniffer-green)
![Languages](https://img.shields.io/badge/Languages-12%20Locales-orange)
![Safety](https://img.shields.io/badge/Anti--Cheat-Safe%20(No%20Memory%20Read)-brightgreen)

Лёгкий, быстрый и безопасный оверлей стамины для **Aion 2** в стиле *Enshrouded / Zelda* или классической шкалы Aion 2 — с точным определением боевой стойки, расчётом доступных доджей и таймером перезарядки.

---

## ✨ Основные возможности / Features

* **100% пассивный перехват пакетов (Npcap):** Никаких DLL-инъекций и чтения памяти — античит игры не видит оверлей.
* **Точный детект боевой стойки (`Op=[21 8D]`):** Мгновенно определяет вход и выход из боя по официальному пакету состояния персонажа (синхронно с блокировкой свитков телепорта). Без ложных срабатываний на хилки, баффы, банки и полёт.
* **Умный расчёт доджей (Мир vs Бой ×2.5):** Автоматически пересчитывает количество доступных кувырков (`×N`), показывает полоску накопления и таймер до следующего заряда.
* **Два стиля отображения:**
  * 🟢 **Кольцо стамины** (по умолчанию) с анимированными волнами энергии и следом после кувырка.
  * ▬ **Прямая шкала** (опционально в настройках) в стиле полоски маны Aion 2.
* **Волны смены стойки:** Заметный импульс наружу при входе в бой (`⚔`) и зелёная волна внутрь при выходе.
* **Гибкая настройка (`⚙`):** Масштаб, свободная трансформация ширины/высоты с сохранением пропорций цифр, прозрачность, цветовые темы, автоскрытие при 100% или режим «Показывать всегда».
* **12 языков интерфейса:** Русский, English, 한국어, 繁體中文, 简体中文, 日本語, Deutsch, Français, Español, Türkçe, Polski, Português.

---

## ⌨️ Управление / Controls

| Действие | Результат |
| :--- | :--- |
| **`F9`** | Включить / выключить режим клика сквозь оверлей (Click-through) |
| **ПКМ по стамине** | Открыть окно настроек `⚙` (когда `F9` разблокирован) |
| **Колёсико мыши** | Быстрое изменение размера при наведении (когда `F9` разблокирован) |
| **Иконка в трее** | Вкл/выкл оверлея, настройка `F9`, настройки и выход |

---

## 🚀 Установка и запуск / Getting Started

1. Установите драйвер **[Npcap](https://npcap.com/)** (при установке обязательно поставьте галочку *"Install Npcap in WinPcap API-compatible Mode"*).
2. В настройках графики **Aion 2** выберите режим экрана **«Оконный без рамок» (Borderless Windowed)**.
3. Скачайте последний `Aion2DpsOverlay.exe` из вкладки **[Releases](https://github.com/TanikXD/aion-2-stamina-bar/releases)**.
4. Запустите программу **от имени Администратора** (необходимо для работы драйвера Npcap).

---

## 🛠 Сборка из исходников / Build from Source

Требуется **[.NET 10 SDK](https://dotnet.microsoft.com/download)**:

```powershell
git clone https://github.com/TanikXD/aion-2-stamina-bar.git
cd aion-2-stamina-bar/Aion2DpsOverlay
dotnet run
```

Сборка одного автономного `.exe`:
```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```
