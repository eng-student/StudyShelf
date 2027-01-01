# StudyShelf

A free app for Windows and Linux that keeps your school files in one window, with a tab for every subject. It opens PDF, Word and PowerPoint files, and works offline.

**[Download the latest version](../../releases/latest)** (Windows 10 or 11, or Linux, 64-bit)

![StudyShelf home page with recent files and subject cards](docs/img/home-en.webp)

## What it does

- Turns each folder inside your school folder into a subject tab
- Opens Word, PowerPoint and Excel files as PDFs with a built-in converter, so you don't need Office
- Highlights and notes that never change your original PDF, with export to a PDF copy
- Translates the text you select (opens Google Translate in your browser)
- Finds any file in any subject (Ctrl+K), and words inside a file
- White, warm or night pages, dark theme and six accent colours
- Small pictures of every page, chapters, text selection and printing
- Stars for the files you need most, and the page you stopped on in every file
- Counts your reading time per day (only on your computer) and has a focus timer
- English, Arabic (right-to-left), French, Spanish, German and Turkish

StudyShelf has no account, no ads and no tracking. See [what it does with your data](docs/privacy.html).

## Install

1. Download `StudyShelf-Setup.exe` from [Releases](../../releases/latest) and open it.
2. The app is not signed yet, so Windows may say it does not know the publisher. If you downloaded it from this page, choose **More info**, then **Run anyway**.
3. Choose your school folder.

### On Linux

Download the file for your system from [Releases](../../releases/latest), open a terminal in that folder and run the command.

| System | Command |
|---|---|
| Ubuntu, Debian, Linux Mint | `sudo apt install ./StudyShelf-Ubuntu-Debian.deb` |
| Fedora | `sudo dnf install ./StudyShelf-Fedora.rpm` |
| Arch, Manjaro | `sudo pacman -S --needed libreoffice-fresh && sudo pacman -U StudyShelf-Arch.pkg.tar.zst` |
| openSUSE Tumbleweed | `sudo zypper install --allow-unsigned-rpm ./StudyShelf-openSUSE.rpm` |

Mono and LibreOffice are added by themselves if they are missing. Tested on Ubuntu 24.04 and 26.04, Debian 13, Fedora 45, Arch and openSUSE Tumbleweed. On openSUSE, Arabic text in menus and file names is not shown correctly, because of how that system builds libgdiplus.

## Something went wrong?

[Open an issue](../../issues). Say what you clicked, your Windows version or Linux system, and add a screenshot if you can. Please hide personal files in the screenshot first.

## Build it yourself

StudyShelf is written in C# (WinForms, .NET Framework 4.8).

1. On Windows, run `dotnet build -c Release` in `src`. On Linux, run `build.sh` (needs Mono).
2. Get `pdfium.dll` for Windows x64 from [pdfium-binaries](https://github.com/bblanchon/pdfium-binaries/releases) (this version uses build 8218) and put it next to `StudyShelf.exe`.
3. For Word and PowerPoint files without Office, extract [LibreOffice](https://www.libreoffice.org/) for Windows x64 and put its `program`, `share` and `presets` folders, and its licence files, in a folder called `converter` next to `StudyShelf.exe`.
4. To build the installer, put `StudyShelf.exe`, `pdfium.dll`, `converter`, `LICENSE.txt` (a copy of `LICENSE`) and `THIRD-PARTY-NOTICES.txt` in `installer`, then run `makensis StudyShelf.nsi` ([NSIS](https://nsis.sourceforge.io)).

5. For the Linux packages, put the Linux x64 `libpdfium.so` from the same pdfium-binaries release in `linux`. Then run `linux/build-rpm.sh` (on Fedora or openSUSE) or `linux/build-deb.sh`, or use `linux/PKGBUILD` on Arch.

The same `StudyShelf.exe` runs on both systems. Everything that differs is in `src/Platform.cs`.

To add or fix a translation, edit `src/lang.txt` (and `src/lang-linux.txt` for words that differ on Linux).

## Licence

StudyShelf is free software under the [GNU GPL](LICENSE), version 3 or later. It includes PDFium and the LibreOffice engine under their own licences: see [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt). StudyShelf is not made or endorsed by The Document Foundation.
