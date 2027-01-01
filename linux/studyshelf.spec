# Packages the already built StudyShelf.exe (build.sh) and Google's PDFium library.
%global debug_package %{nil}
%global __strip /bin/true
%global __requires_exclude ^mono\\(
%global __provides_exclude_from ^%{_libdir}/studyshelf/.*$
%{!?_metainfodir: %global _metainfodir %{_datadir}/metainfo}
%global appid io.github.eng_student.StudyShelf

Name:           studyshelf
Version:        3.5
Release:        1%{?dist}
Summary:        Read your school files, one tab per subject
License:        GPL-3.0-or-later AND Apache-2.0 AND BSD-3-Clause
URL:            https://eng-student.github.io/StudyShelf/
Source0:        studyshelf-%{version}.tar.gz
ExclusiveArch:  x86_64

%if 0%{?suse_version}
Requires:       mono-core
Requires:       mono-winforms
Requires:       mono-data
Requires:       libgdiplus0
Requires:       libX11-6
Requires:       libXi6
Requires:       libreoffice-writer
Requires:       libreoffice-impress
Requires:       libreoffice-calc
Requires:       (zenity or kdialog)
Suggests:       zenity
Requires:       glib2-tools
Requires:       xdg-utils
Requires:       hicolor-icon-theme
Requires:       inter-fonts
Requires:       google-noto-sans-arabic-fonts
%else
BuildRequires:  desktop-file-utils
BuildRequires:  libappstream-glib

Requires:       mono-core%{?_isa}
Requires:       mono-winforms%{?_isa}
Requires:       mono-data%{?_isa}
Requires:       libgdiplus%{?_isa}
Requires:       libreoffice-writer%{?_isa}
Requires:       libreoffice-impress%{?_isa}
Requires:       libreoffice-calc%{?_isa}
Requires:       (zenity or kdialog)
Suggests:       zenity
Requires:       glib2
Requires:       libX11%{?_isa}
Requires:       libXi%{?_isa}
Requires:       xdg-utils
Requires:       hicolor-icon-theme
Requires:       rsms-inter-fonts
Requires:       google-noto-sans-arabic-vf-fonts
%endif
Provides:       bundled(pdfium) = 161.0.8218

%description
StudyShelf keeps your school files in one window, with a tab for every subject.
It opens PDF, Word and PowerPoint files, and lets you highlight text and add
notes without changing the original file. It works offline.

%prep
%autosetup

%build

%install
install -Dpm644 StudyShelf.exe %{buildroot}%{_libdir}/studyshelf/StudyShelf.exe
install -Dpm755 libpdfium.so %{buildroot}%{_libdir}/studyshelf/libpdfium.so
install -Dpm755 studyshelf %{buildroot}%{_bindir}/studyshelf
install -Dpm644 %{appid}.desktop %{buildroot}%{_datadir}/applications/%{appid}.desktop
install -Dpm644 %{appid}.metainfo.xml %{buildroot}%{_metainfodir}/%{appid}.metainfo.xml
for s in 16 24 32 48 64 128 256; do
  install -Dpm644 icon-$s.png %{buildroot}%{_datadir}/icons/hicolor/${s}x${s}/apps/%{appid}.png
done

%check
%if ! 0%{?suse_version}
desktop-file-validate %{buildroot}%{_datadir}/applications/%{appid}.desktop
appstream-util validate-relax --nonet %{buildroot}%{_metainfodir}/%{appid}.metainfo.xml
%endif

%files
%license LICENSE licenses
%{_bindir}/studyshelf
%{_libdir}/studyshelf/
%{_datadir}/applications/%{appid}.desktop
%{_metainfodir}/%{appid}.metainfo.xml
%{_datadir}/icons/hicolor/*/apps/%{appid}.png

%changelog
* Fri Jan 01 2027 eng-student <eng-student@users.noreply.github.com> - 3.5-1
- Warm and night page colours, page thumbnails, starred files, accent colours
- Search in all subjects, focus timer and reading time per day
- Scrolling no longer stops after minimizing or switching subjects
- Translate selected text in the browser

* Wed Dec 23 2026 eng-student <eng-student@users.noreply.github.com> - 3.3-1
- First Fedora package
