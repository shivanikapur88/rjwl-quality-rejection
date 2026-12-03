#!/bin/bash
S=/tmp/claude-0/-home-user/6a0dccf8-a11e-5c3c-9107-aa8f36d4cac3/scratchpad
export NODE_PATH="/usr/local/lib/node_modules_global:$S/harness/node_modules"; W=$S/v39/work; cd $S/harness; export DIE_UNICODE_TABLES=$S/v32/uni
rm -rf $W/card; mkdir -p $W/card; node v29die.js $S/v39/syn $W/card $S/harness $S/v24/blobs > $W/die_result.json
$S/v39/final_run.sh
timeout 900 node v37upload.js $S/harness/v39_syn.html $S/v31/wbgen/synthetic_month.xlsx $S/v23/wb/totalOnly.xlsx $S/v23/wb/base.xlsx > $W/upload37_result.json
timeout 900 node v38upload.js $S/harness/v39_syn.html $S/v31/wbgen/synthetic_month.xlsx $S/v39/wb/end30.xlsx $S/v39/wb/start01.xlsx $S/v39/wb/interim30.xlsx $S/v39/wb/nogdc.xlsx > $W/upload38_result.json
timeout 900 node v39upload.js $S/harness/v39_syn.html $S/v31/wbgen/synthetic_month.xlsx $S/v39/wb/norow30.xlsx $S/v39/wb/runout0.xlsx $S/v39/wb/swap.xlsx $S/v39/wb/partial_mc.xlsx $S/v39/wb/prefilled.xlsx > $W/upload39_result.json
timeout 600 node v39overview.js $S/v39/syn > $W/overview39_result.json
timeout 600 node v31upload.js $S/harness/v39_syn.html $S/v31/wbgen/synthetic_month.xlsx > $W/upload_result.json
python3 -I $S/v29/tools/run_die_cases.py $S/v29/tools $S/v39/dc > $W/die_cases.txt 2>&1
python3 -I $S/v29/tools/run_importer_cases.py $S/v29/tools $S/v39/ic > $W/importer_cases.txt 2>&1
python3 -I $S/v29/tools/test_publish_plan.py $S/v29/tools $W/pp > $W/publish_plan_cases.txt 2>&1
python3 - <<PY
import json; W='$W/'
for f in ('die','load','overview','upload','upload37','upload38','upload39','overview39'): r=json.load(open(W+f+'_result.json')); print(f, r['all'], len(r['ok']), [k for k,v in r['ok'].items() if not v])
for f in ('die_cases','importer_cases','publish_plan_cases'): r=json.loads(open(W+f+'.txt').read().strip().splitlines()[-1]); print(f, len(r['cases']), r['all'], [k for k,v in r['cases'].items() if not v])
PY
/tmp/claude-0/-home-user/6a0dccf8-a11e-5c3c-9107-aa8f36d4cac3/scratchpad/v39/mobile_step.sh
echo ALL_DONE
