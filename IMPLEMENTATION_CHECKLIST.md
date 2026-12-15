# Surface Studio Pro — Implementation Checklist

| # | Requirement | Implementing Source File(s) |
|---|---|---|
| 1–2 | Replace placeholder pages & wire all services via MVVM | `src/SurfaceStudioPro/ViewModels/MainViewModel.cs`, `src/SurfaceStudioPro/ViewModels/RelayCommand.cs`, `src/SurfaceStudioPro/Views/MainWindow.xaml`, `src/SurfaceStudioPro/Views/MainWindow.xaml.cs` |
| 3 | Dashboard with CPU, RAM, SSD, GPU & battery cards/history | `src/SurfaceStudioPro/Services/TelemetryServices.cs`, `src/SurfaceStudioPro/ViewModels/MainViewModel.cs`, `src/SurfaceStudioPro/Views/MainWindow.xaml` |
| 4–7 | Smart Boost preview, backup before apply, rollback, reversible vs. irreversible split & audit log | `src/SurfaceStudioPro/Services/OptimizationAndManagementServices.cs`, `src/SurfaceStudioPro/ViewModels/MainViewModel.cs` |
| 8 | Startup Manager with enable/disable & protected IME/security guardrails | `src/SurfaceStudioPro/Services/OptimizationAndManagementServices.cs` (`StartupManagerService`), `src/SurfaceStudioPro/ViewModels/MainViewModel.cs` |
| 9 | Storage Cleaner with file preview, safe folder exclusion & confirmation dialog | `src/SurfaceStudioPro/Services/OptimizationAndManagementServices.cs` (`StorageCleanerService`), `src/SurfaceStudioPro/ViewModels/MainViewModel.cs` |
| 10 | Battery Intelligence (health %, capacity history, `powercfg /batteryreport`, no fake repair claims) | `src/SurfaceStudioPro/Services/TelemetryServices.cs` (`BatteryService`), `src/SurfaceStudioPro/ViewModels/MainViewModel.cs` |
| 11 | Turbo, Balanced, Cinema & Battery Saver profiles | `src/SurfaceStudioPro/Services/OptimizationAndManagementServices.cs` (`OptimizationService.ApplyProfileAsync`), `src/SurfaceStudioPro/ViewModels/MainViewModel.cs` |
| 12 | Entertainment Hub (Netflix, YouTube, Prime Video, Spotify) | `src/SurfaceStudioPro/ViewModels/MainViewModel.cs` (`EntertainmentShortcuts`), `src/SurfaceStudioPro/Views/MainWindow.xaml` |
| 13–14 | Light/Dark themes & English/Japanese localization | `src/SurfaceStudioPro/Resources/Themes/DarkTheme.xaml`, `LightTheme.xaml`, `Resources/Strings.en.xaml`, `Strings.ja.xaml`, `App.xaml.cs` |
| 15–16 | Custom `.ico` icon & Inno Setup installer with Start Menu / optional Desktop shortcuts | `assets/SurfaceStudioPro.ico`, `src/SurfaceStudioPro/SurfaceStudioPro.csproj`, `installer/SurfaceStudioPro.iss` |
| 17 | Non-overlapping telemetry polling (`SemaphoreSlim`) & pause when minimized | `src/SurfaceStudioPro/ViewModels/MainViewModel.cs` (`PollTelemetryAsync`, `SetWindowMinimized`), `MainWindow.xaml.cs` |
| 18–20 | Expanded unit tests, GitHub Actions workflow & Defender/Update/IME preservation | `tests/SurfaceStudioPro.Tests/CoreLogicTests.cs`, `.github/workflows/build-windows.yml` |
