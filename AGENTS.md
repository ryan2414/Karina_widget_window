# Repository Guidelines

Karina is a Windows desktop widget that shows the time remaining until the end of the workday.

## Project Structure & Module Organization

`App.xaml` starts the WPF application. `Widget.xaml` defines the desktop overlay, and `Widget.xaml.cs` handles the system tray, photos, and preferences. `Schedule.cs` calculates the Korean countdown message from the current local time. `Assets/` holds the embedded photos. Each photo has a matching opacity mask in `Assets/Masks/`.

The tray's **내 사진 폴더 열기** command opens `CustomPhotos/` at the project root. Builds distributed outside the repository use a folder of the same name beside the executable. Put PNG, JPEG, or BMP files directly in that folder to use them on the next popup or photo change. The widget falls back to its embedded photos when the folder has no readable images.

## Build, Test, and Development Commands

Install the .NET 10 SDK on Windows and run these commands from the repository root:

- `dotnet run --project Karina.csproj` launches the widget. Use its system tray menu to exit.
- `dotnet build Karina.csproj -c Release` checks the release build and produces `bin/Release/net10.0-windows/Karina.exe`.
- `dotnet run --project tests/ScheduleChecks.csproj` checks countdown boundaries and preferences without opening the widget.

## Coding Style & Testing

Use four-space indentation, PascalCase for C# types and methods, and camelCase for private fields and local variables. Keep schedule calculations separate from the WPF UI so boundary times can be checked with fixed inputs. For a UI change, launch the widget and check the tray menu, photo switching, and placement above the taskbar. For a schedule change, check the last second before closing, the closing time, and Sunday.

## Commits & Pull Requests

Use short, imperative commit subjects, for example `Add repository guidelines`. Keep each commit focused on one change. In pull requests, explain what changed and why, list the checks you ran and their results, and link a related issue when one exists. Include screenshots for visible UI changes when they help reviewers verify the result.
