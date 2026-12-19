# Roundtable installer Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task.

**Goal:** Ship the app as Roundtable with an installer built by GitHub Actions, in-app updates, and a sound ring per program.
**Architecture:** Pure decisions live in `Mesa.Core` with tests; Windows parts in `Mesa.Engine` and `Mesa.App`. `installer/build.ps1` is the one build used here and in CI.
**Tech Stack:** .NET 10, WPF, Inno Setup 6.7.3, GitHub Actions.
**Spec:** `docs/superpowers/specs/2026-12-19-roundtable-installer-design.md`

## Global Constraints
- First release is 1.0, then 1.1, 1.2. Tags `vX.Y`; installer `Roundtable-Setup-X.Y.exe`.
- User text in English; installer also in Brazilian Portuguese. Namespaces stay `Mesa.*`.

## Review Focus
- Old Mesa still running at first launch: it is asked to quit, and two engines never run.
- Settings already moved: newer ones are never overwritten.
- Broken, foreign or older release answers: no update tab.
- A download that does not match its SHA-256: deleted, never run.
- A program that goes quiet or a muted channel: its ring falls to nothing.

### Task 1: Ring per program
- [x] Tests in `AudioTests`: `Mixer.Levels()` (`Dictionary<string, float>`) by source name, zero when muted, falls when quiet.
- [x] `Mixer.AddSource(ChannelId, string name = "")`; `EngineView.Levels`; `TableView` draws them.
### Task 2: Name and data
- [x] Tests in `AppFolderTests`: `AppFolder.BringOver(from, to)` copies `state.json` and `theme.txt` only when missing.
- [x] Assembly `Roundtable`; `Legacy.TakeOver()`; `Ffmpeg.Clips()` lists both folders.
### Task 3: Quit signal and start with Windows
- [x] `QuitSignal.Listen(Action)`, `--quit`, `--signin`; `Autostart` knows the machine entry and the per-user refusal.
### Task 4: Updates
- [x] Tests in `UpdateTests`: `Update.Newer(string json, Version current)`.
- [x] `Updater` downloads, checks and runs the installer; the Update tab.
### Task 5: Microphone priority
- [x] Tests in `MicPriorityTests`: `MicPriority.Follow(active, current)` and `Raise(id)`.
- [x] `Microphone.MakeDefault`; the list in Settings.
### Task 6: Installer and pipeline
- [x] `installer/roundtable.iss`, `installer/build.ps1`, `installer/smoke.ps1`, `.github/workflows/installer.yml`.
