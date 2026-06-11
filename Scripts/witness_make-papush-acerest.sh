#!/usr/bin/env bash
# ════════════════════════════════════════════════════════
# Witness Build — Auto-Discovered Script
# Generated: 2026-05-05 09:29:57
# Push Folder: /root/tmp_papush_acerestsvc_installer
# Services discovered: 2
# Artifact: make-papush-acerest.sh
# ════════════════════════════════════════════════════════

# ── PaPush Script: make-papush-acerest.sh (already executed) ──
# cd /root/
# wget https://jenkins.tools.igt.com/job/ACERESTCore/job/ADIR-ACERESTCore/job/proto%252Fwitness-demo/2/artifact/tools/make-papush-acerest.sh -O make-papush-acerest.sh
# chmod 777 make-papush-acerest.sh
# ./make-papush-acerest.sh

cd /root
ls
cd /root/tmp_papush_acerestsvc_installer
ls

# ── Service 1/2: tmp_papush_acerestsvc_installer ──
cd '/root/tmp_papush_acerestsvc_installer/470005948_ACEREST_SVC_2.4.1'/
ls
mkdir -p WitnessBuild
cd 'Image'/
ls
sha1sum '470005948_ACEREST_SVC_2.4.1.tar.gz' > '../WitnessBuild/470005948_ACEREST_SVC_2.4.1.tar.gz.sha1'
cd ..
cd 'Src'/
ls
sha1sum 'acerestsvc-sources.tgz' > '../WitnessBuild/acerestsvc-sources.tgz.sha1'
cd ..

# ── Service 2/2: tmp_papush_acerestsvc_installer ──
cd '/root/tmp_papush_acerestsvc_installer/470005949_ACEREST_Installer_2.4.1'/
ls
mkdir -p WitnessBuild
cd 'Image'/
ls
sha1sum '470005949_ACEREST_Installer_2.4.1.tar.gz' > '../WitnessBuild/470005949_ACEREST_Installer_2.4.1.tar.gz.sha1'
cd ..

# ── Jenkins Build Log ──
cd '/root/tmp_papush_acerestsvc_installer/470005948_ACEREST_SVC_2.4.1/WitnessBuild/'
ls
wget 'https://jenkins.tools.igt.com/job/ACERESTCore/job/ADIR-ACERESTCore/job/proto%252Fwitness-demo/2/console'
ls
mv console build.log
sha1sum build.log > build.log.sha1
ls

# ── Verify SHA1 checksums ──
cd '/root/tmp_papush_acerestsvc_installer/470005948_ACEREST_SVC_2.4.1/WitnessBuild/'
ls
cat '470005948_ACEREST_SVC_2.4.1.tar.gz.sha1'
cat 'acerestsvc-sources.tgz.sha1'
cat build.log.sha1

cd '/root/tmp_papush_acerestsvc_installer/470005949_ACEREST_Installer_2.4.1/WitnessBuild/'
ls
cat '470005949_ACEREST_Installer_2.4.1.tar.gz.sha1'

# ── Done ──
