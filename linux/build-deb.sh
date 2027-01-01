#!/bin/sh
# Builds the package for Debian, Ubuntu, Linux Mint and similar. Needs dpkg-deb, ../StudyShelf.exe and libpdfium.so (Linux x64) in this folder.
set -e
cd "$(dirname "$0")"
V=$(sed -n 's/^Version: *//p' studyshelf.spec); ID=io.github.eng_student.StudyShelf
T=$(mktemp -d); D="$T/studyshelf"
install -Dm644 ../StudyShelf.exe "$D/usr/lib/studyshelf/StudyShelf.exe"
install -Dm644 libpdfium.so "$D/usr/lib/studyshelf/libpdfium.so"
mkdir -p "$D/usr/bin"; sed 's#/usr/lib64/#/usr/lib/#' studyshelf > "$D/usr/bin/studyshelf"; chmod 755 "$D/usr/bin/studyshelf"
install -Dm644 $ID.desktop "$D/usr/share/applications/$ID.desktop"
install -Dm644 $ID.metainfo.xml "$D/usr/share/metainfo/$ID.metainfo.xml"
for s in 16 24 32 48 64 128 256; do install -Dm644 icon-$s.png "$D/usr/share/icons/hicolor/${s}x${s}/apps/$ID.png"; done
mkdir -p "$D/usr/share/doc/studyshelf" "$D/DEBIAN"
{ echo "StudyShelf - https://github.com/eng-student/StudyShelf"; echo "Copyright 2026-2027 eng-student"; echo
  echo "License: GPL-3.0-or-later. Full text: /usr/share/common-licenses/GPL-3"; echo
  echo "libpdfium.so: PDFium 161.0.8218, https://pdfium.googlesource.com/pdfium/"; echo "Licences of PDFium and the libraries inside it:"
  for f in licenses/*; do printf '\n==== %s ====\n\n' "$(basename "$f")"; cat "$f"; done; } > "$D/usr/share/doc/studyshelf/copyright"
chmod 644 "$D/usr/share/doc/studyshelf/copyright"
cat > "$D/DEBIAN/control" <<C
Package: studyshelf
Version: $V
Architecture: amd64
Maintainer: eng-student <eng-student@users.noreply.github.com>
Installed-Size: $(du -sk "$D/usr" | cut -f1)
Depends: mono-runtime, libmono-system-windows-forms4.0-cil, libmono-system-drawing4.0-cil, libmono-system-core4.0-cil, libmono-system-runtime-serialization4.0-cil, libmono-microsoft-csharp4.0-cil, libgdiplus, libc6, libx11-6, libxi6, zenity | kdialog, libglib2.0-bin, xdg-utils, libreoffice-writer, libreoffice-impress, libreoffice-calc, fonts-inter, fonts-noto-core
Section: text
Priority: optional
Homepage: https://eng-student.github.io/StudyShelf/
Description: Read your school files, one tab per subject
 StudyShelf keeps your school files in one window, with a tab for every
 subject. It opens PDF, Word and PowerPoint files, and lets you highlight
 text and add notes without changing the original file. It works offline.
C
dpkg-deb --root-owner-group -Zxz --build "$D" "studyshelf_${V}_amd64.deb"
echo done: studyshelf_${V}_amd64.deb
