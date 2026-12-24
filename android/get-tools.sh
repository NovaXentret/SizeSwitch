#!/bin/bash
# Downloads the open-source tools build.sh needs into android/tools (about 160 MB). Linux.
set -e; cd "$(dirname "$0")"; mkdir -p tools; cd tools
G=https://dl.google.com/dl/android/maven2; M=https://repo.maven.apache.org/maven2
curl -fLo aapt2.jar $G/com/android/tools/build/aapt2/8.5.2-11315950/aapt2-8.5.2-11315950-linux.jar && unzip -qo aapt2.jar aapt2 && chmod +x aapt2
curl -fLo r8.jar $G/com/android/tools/r8/8.5.35/r8-8.5.35.jar
curl -fLo android-all.jar $M/org/robolectric/android-all/14-robolectric-10818077/android-all-14-robolectric-10818077.jar
