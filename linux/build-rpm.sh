#!/bin/sh
# Run on Fedora: sudo dnf install rpm-build desktop-file-utils libappstream-glib
# Needs ../StudyShelf.exe (from ../build.sh) and libpdfium.so for Linux x64 in this folder.
set -e
cd "$(dirname "$0")"
V=$(sed -n 's/^Version: *//p' studyshelf.spec)
T=$(mktemp -d); D="$T/studyshelf-$V"; mkdir -p "$D" "$T/SOURCES"
cp -r ../StudyShelf.exe ../LICENSE libpdfium.so studyshelf licenses icon-*.png io.github.* "$D"
tar -C "$T" -czf "$T/SOURCES/studyshelf-$V.tar.gz" "studyshelf-$V"
rpmbuild -bb --define "_topdir $T" studyshelf.spec
cp "$T"/RPMS/x86_64/*.rpm .
rm -rf "$T"
