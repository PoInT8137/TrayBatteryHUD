# TrayBatteryHUD

Компактный виджет для **Windows 11** на базе **C# (.NET 8 + WPF)**, отображающий уровень заряда беспроводных устройств прямо на панели задач около системного трея.

## Возможности
- **Беспроводные устройства:**
  - **Bluetooth Classic и BLE** (через нативный `CfgMgr32` / `DEVPKEY_Device_BatteryPercentage`).
  - **Радиоканал 2.4 ГГц (USB-донглы)** (через `HidSharp`: Compx CX52850 / VGN / ATK / Darmoshark, Logitech HID++).
  - **Беспроводные геймпады Xbox** (через `XInput`).
  - Проводные устройства и встроенная батарея ноутбука не отображаются.
- **Интеграция с Windows 11:**
  - Полупрозрачная стеклянная плашка с мини-индикаторами заряда, подстраивается под светлую и тёмную тему системы.
  - Позиционирование слева от трея, над треем или свободное перетаскивание.
  - Не перехватывает фокус (`WS_EX_NOACTIVATE`) и не отображается в `Alt+Tab` (`WS_EX_TOOLWINDOW`).
  - Автоматически скрывается в полноэкранных играх и видео (`SHQueryUserNotificationState`).
  - Мгновенно обновляется при подключении/отключении устройств (`WM_DEVICECHANGE`).
- **Flyout и настройки:**
  - По клику на плашку открывается подробная карточка со всеми устройствами и прогресс-барами.
  - Настройка интервала опроса, порога низкого заряда и автозапуска с Windows.

## Сборка и запуск

Требуется [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```powershell
dotnet build TrayBatteryHUD.sln -c Release
```

Для сборки автономного `.exe` без внешних зависимостей:

```powershell
dotnet publish src\TrayBatteryHUD\TrayBatteryHUD.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```
