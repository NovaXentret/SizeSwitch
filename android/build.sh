#!/bin/bash
# Run get-tools.sh once first. Also needs a JDK (17 or newer), zip, zipalign and apksigner (on Ubuntu: apt install zipalign apksigner).
# KEY is the path to your signing key and KEYPASS is its password. Never commit either one.
# To make a key: keytool -genkeypair -keystore key.jks -alias sizeswitch -keyalg RSA -keysize 3072 -validity 10950
set -e; cd "$(dirname "$0")"; A=${ADK:-tools}; O=out; rm -rf $O; mkdir -p $O/classes $O/gen $O/dex
$A/aapt2 compile --dir res -o $O/res.zip
$A/aapt2 link -I $A/android-all.jar --manifest AndroidManifest.xml --java $O/gen --auto-add-overlay -o $O/base.apk $O/res.zip
javac -nowarn --release 8 -Xlint:-options -cp $A/android-all.jar -d $O/classes $(find java $O/gen -name '*.java')
java -cp $A/r8.jar com.android.tools.r8.D8 --release --min-api 26 --lib $A/android-all.jar --output $O/dex $(find $O/classes -name '*.class')
(cd $O/dex && zip -q ../base.apk classes.dex); zipalign -f 4 $O/base.apk $O/aligned.apk
apksigner sign --ks "$KEY" --ks-pass env:KEYPASS --out $O/SizeSwitch.apk $O/aligned.apk; rm -f $O/SizeSwitch.apk.idsig
