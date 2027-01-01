#!/bin/sh
cd "$(dirname "$0")/src" && mcs -target:winexe -platform:x64 -unsafe -optimize+ -sdk:4.5 -nowarn:414,169,649 -win32icon:app.ico -resource:lang.txt,lang.txt -resource:lang-linux.txt,lang-linux.txt -resource:app.ico,app.ico \
  -r:System.Windows.Forms.dll -r:System.Drawing.dll -r:Microsoft.CSharp.dll -r:Microsoft.VisualBasic.dll -r:System.Runtime.Serialization.dll -r:System.Core.dll -out:../StudyShelf.exe *.cs
