#!/usr/bin/env bash
# ════════════════════════════════════════════════════════
# Witness Build — Auto-Discovered Script
# Generated: 2026-12-10 09:43:37
# Push Folder: /root/make-acerest-installer
# Services discovered: 9
# Artifact: make-acerest-papush.sh
# ════════════════════════════════════════════════════════

# ── PaPush Script: make-acerest-papush.sh (already executed) ──
# cd /root/
# wget https://jenkins.tools.igt.com/job/ACERESTCore/job/ACEREST.UmbrellaChart/job/release%2FACEREST_3.0/76/artifact/tools/make-acerest-papush.sh -O make-acerest-papush.sh
# chmod 777 make-acerest-papush.sh
# ./make-acerest-papush.sh

cd /root
ls
cd /root/make-acerest-installer
ls

# ── Service 1/9: ACEREST_BOM ──
cd '/root/make-acerest-installer/ACEREST3.0/ACEREST_BOM/470006084_ACE_REST_BOM_3.0'/
ls
mkdir -p WitnessBuild
cd '470006084_Image'/
ls
sha1sum '470005948_ACEREST_SVC_2.4.1.tar.gz' > '../WitnessBuild/470005948_ACEREST_SVC_2.4.1.tar.gz.sha1'
sha1sum '470006085_ACE_REST_INSTALLER_3.0.tar.gz' > '../WitnessBuild/470006085_ACE_REST_INSTALLER_3.0.tar.gz.sha1'
sha1sum '470006086_AR_CONFIG_SVC_1.0.tar.gz' > '../WitnessBuild/470006086_AR_CONFIG_SVC_1.0.tar.gz.sha1'
sha1sum '470006087_AR_MARKETINGOPS_SVC_1.0.tar.gz' > '../WitnessBuild/470006087_AR_MARKETINGOPS_SVC_1.0.tar.gz.sha1'
sha1sum '470006088_AR_PLAYERSEARCH_SVC_1.0.tar.gz' > '../WitnessBuild/470006088_AR_PLAYERSEARCH_SVC_1.0.tar.gz.sha1'
sha1sum '470006089_AR_PLAYEREVAL_SVC_1.0.tar.gz' > '../WitnessBuild/470006089_AR_PLAYEREVAL_SVC_1.0.tar.gz.sha1'
sha1sum '470006090_AR_BUCKETSBALANCES_SVC_1.0.tar.gz' > '../WitnessBuild/470006090_AR_BUCKETSBALANCES_SVC_1.0.tar.gz.sha1'
sha1sum '470006091_AR_PLAYEROPS_SVC_1.0.tar.gz' > '../WitnessBuild/470006091_AR_PLAYEROPS_SVC_1.0.tar.gz.sha1'
cd ..

# ── Service 2/9: ACEREST_BucketsBalances_Service ──
cd '/root/make-acerest-installer/ACEREST3.0/ACEREST_BucketsBalances_Service/470006090_AR_BUCKETSBALANCES_SVC_1.0'/
ls
mkdir -p WitnessBuild
cd 'Image'/
ls
sha1sum '470006090_AR_BUCKETSBALANCES_SVC_1.0.tar.gz' > '../WitnessBuild/470006090_AR_BUCKETSBALANCES_SVC_1.0.tar.gz.sha1'
cd ..
cd 'Src'/
ls
sha1sum 'bucketsbalancessvc-sources.tgz' > '../WitnessBuild/bucketsbalancessvc-sources.tgz.sha1'
cd ..

# ── Service 3/9: ACEREST_Config_Service ──
cd '/root/make-acerest-installer/ACEREST3.0/ACEREST_Config_Service/470006086_AR_CONFIG_SVC_1.0'/
ls
mkdir -p WitnessBuild
cd 'Image'/
ls
sha1sum '470006086_AR_CONFIG_SVC_1.0.tar.gz' > '../WitnessBuild/470006086_AR_CONFIG_SVC_1.0.tar.gz.sha1'
cd ..
cd 'Src'/
ls
sha1sum 'acerest-configsvc-sources.tgz' > '../WitnessBuild/acerest-configsvc-sources.tgz.sha1'
cd ..

# ── Service 4/9: ACEREST_Installer ──
cd '/root/make-acerest-installer/ACEREST3.0/ACEREST_Installer/470006085_ACE_REST_INSTALLER_3.0'/
ls
mkdir -p WitnessBuild
cd 'Image'/
ls
sha1sum '470006085_ACE_REST_INSTALLER_3.0.tar.gz' > '../WitnessBuild/470006085_ACE_REST_INSTALLER_3.0.tar.gz.sha1'
cd ..

# ── Service 5/9: ACEREST_Legacy_Service ──
cd '/root/make-acerest-installer/ACEREST3.0/ACEREST_Legacy_Service/470005948_ACEREST_SVC_2.4.1'/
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

# ── Service 6/9: ACEREST_MarketingOps_Service ──
cd '/root/make-acerest-installer/ACEREST3.0/ACEREST_MarketingOps_Service/470006087_AR_MARKETINGOPS_SVC_1.0'/
ls
mkdir -p WitnessBuild
cd 'Image'/
ls
sha1sum '470006087_AR_MARKETINGOPS_SVC_1.0.tar.gz' > '../WitnessBuild/470006087_AR_MARKETINGOPS_SVC_1.0.tar.gz.sha1'
cd ..
cd 'Src'/
ls
sha1sum 'marketingopssvc-sources.tgz' > '../WitnessBuild/marketingopssvc-sources.tgz.sha1'
cd ..

# ── Service 7/9: ACEREST_PlayerEval_Service ──
cd '/root/make-acerest-installer/ACEREST3.0/ACEREST_PlayerEval_Service/470006089_AR_PLAYEREVAL_SVC_1.0'/
ls
mkdir -p WitnessBuild
cd 'Image'/
ls
sha1sum '470006089_AR_PLAYEREVAL_SVC_1.0.tar.gz' > '../WitnessBuild/470006089_AR_PLAYEREVAL_SVC_1.0.tar.gz.sha1'
cd ..
cd 'Src'/
ls
sha1sum 'playerevalsvc-sources.tgz' > '../WitnessBuild/playerevalsvc-sources.tgz.sha1'
cd ..

# ── Service 8/9: ACEREST_PlayerOps_Service ──
cd '/root/make-acerest-installer/ACEREST3.0/ACEREST_PlayerOps_Service/470006091_AR_PLAYEROPS_SVC_1.0'/
ls
mkdir -p WitnessBuild
cd 'Image'/
ls
sha1sum '470006091_AR_PLAYEROPS_SVC_1.0.tar.gz' > '../WitnessBuild/470006091_AR_PLAYEROPS_SVC_1.0.tar.gz.sha1'
cd ..
cd 'Src'/
ls
sha1sum 'playeropssvc-sources.tgz' > '../WitnessBuild/playeropssvc-sources.tgz.sha1'
cd ..

# ── Service 9/9: ACEREST_PlayerSearch_Service ──
cd '/root/make-acerest-installer/ACEREST3.0/ACEREST_PlayerSearch_Service/470006088_AR_PLAYERSEARCH_SVC_1.0'/
ls
mkdir -p WitnessBuild
cd 'Image'/
ls
sha1sum '470006088_AR_PLAYERSEARCH_SVC_1.0.tar.gz' > '../WitnessBuild/470006088_AR_PLAYERSEARCH_SVC_1.0.tar.gz.sha1'
cd ..
cd 'Src'/
ls
sha1sum 'playersearchsvc-sources.tgz' > '../WitnessBuild/playersearchsvc-sources.tgz.sha1'
cd ..

# ── Jenkins Build Log ──
cd '/root/make-acerest-installer/ACEREST3.0/ACEREST_BucketsBalances_Service/470006090_AR_BUCKETSBALANCES_SVC_1.0/WitnessBuild/'
ls
wget 'https://jenkins.tools.igt.com/job/ACERESTCore/job/ACEREST.UmbrellaChart/job/release%2FACEREST_3.0/76/console'
ls
mv console build.log
sha1sum build.log > build.log.sha1
ls

# ── Verify SHA1 checksums ──
cd '/root/make-acerest-installer/ACEREST3.0/ACEREST_BOM/470006084_ACE_REST_BOM_3.0/WitnessBuild/'
ls
cat '470005948_ACEREST_SVC_2.4.1.tar.gz.sha1'
cat '470006085_ACE_REST_INSTALLER_3.0.tar.gz.sha1'
cat '470006086_AR_CONFIG_SVC_1.0.tar.gz.sha1'
cat '470006087_AR_MARKETINGOPS_SVC_1.0.tar.gz.sha1'
cat '470006088_AR_PLAYERSEARCH_SVC_1.0.tar.gz.sha1'
cat '470006089_AR_PLAYEREVAL_SVC_1.0.tar.gz.sha1'
cat '470006090_AR_BUCKETSBALANCES_SVC_1.0.tar.gz.sha1'
cat '470006091_AR_PLAYEROPS_SVC_1.0.tar.gz.sha1'

cd '/root/make-acerest-installer/ACEREST3.0/ACEREST_BucketsBalances_Service/470006090_AR_BUCKETSBALANCES_SVC_1.0/WitnessBuild/'
ls
cat '470006090_AR_BUCKETSBALANCES_SVC_1.0.tar.gz.sha1'
cat 'bucketsbalancessvc-sources.tgz.sha1'
cat build.log.sha1

cd '/root/make-acerest-installer/ACEREST3.0/ACEREST_Config_Service/470006086_AR_CONFIG_SVC_1.0/WitnessBuild/'
ls
cat '470006086_AR_CONFIG_SVC_1.0.tar.gz.sha1'
cat 'acerest-configsvc-sources.tgz.sha1'

cd '/root/make-acerest-installer/ACEREST3.0/ACEREST_Installer/470006085_ACE_REST_INSTALLER_3.0/WitnessBuild/'
ls
cat '470006085_ACE_REST_INSTALLER_3.0.tar.gz.sha1'

cd '/root/make-acerest-installer/ACEREST3.0/ACEREST_Legacy_Service/470005948_ACEREST_SVC_2.4.1/WitnessBuild/'
ls
cat '470005948_ACEREST_SVC_2.4.1.tar.gz.sha1'
cat 'acerestsvc-sources.tgz.sha1'

cd '/root/make-acerest-installer/ACEREST3.0/ACEREST_MarketingOps_Service/470006087_AR_MARKETINGOPS_SVC_1.0/WitnessBuild/'
ls
cat '470006087_AR_MARKETINGOPS_SVC_1.0.tar.gz.sha1'
cat 'marketingopssvc-sources.tgz.sha1'

cd '/root/make-acerest-installer/ACEREST3.0/ACEREST_PlayerEval_Service/470006089_AR_PLAYEREVAL_SVC_1.0/WitnessBuild/'
ls
cat '470006089_AR_PLAYEREVAL_SVC_1.0.tar.gz.sha1'
cat 'playerevalsvc-sources.tgz.sha1'

cd '/root/make-acerest-installer/ACEREST3.0/ACEREST_PlayerOps_Service/470006091_AR_PLAYEROPS_SVC_1.0/WitnessBuild/'
ls
cat '470006091_AR_PLAYEROPS_SVC_1.0.tar.gz.sha1'
cat 'playeropssvc-sources.tgz.sha1'

cd '/root/make-acerest-installer/ACEREST3.0/ACEREST_PlayerSearch_Service/470006088_AR_PLAYERSEARCH_SVC_1.0/WitnessBuild/'
ls
cat '470006088_AR_PLAYERSEARCH_SVC_1.0.tar.gz.sha1'
cat 'playersearchsvc-sources.tgz.sha1'

# ── Done ──
