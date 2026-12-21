"""Check invalid register settings on the built API before any database can be used."""
import os
from pathlib import Path
import secrets
import subprocess
import sys

api = Path(sys.argv[1]).resolve()
assert (api/'Quality.Api.dll').is_file()
env = {k:v for k,v in os.environ.items() if k in ('DOTNET_ROOT','HOME','PATH','DOTNET_PROCESSOR_COUNT')}
env.update({'ConnectionStrings__'+name:'Server=127.0.0.1,1;Connect Timeout=1'
            for name in ['Master','GdcEntries','CncEntries','PreEntries','FinalEntries']})
env.update(Jwt__Key=secrets.token_hex(32), ASPNETCORE_URLS='http://127.0.0.1:0')
for setting, value in [('AllocationPublishers','2,broken'),('AllocationPublishers','-2'),
                       ('AllocationPublishers','3,,9'),('AllocationPublishers','2147483648'),
                       ('ApprovalLevels','3'),('ApprovalLevels','0'),('ApprovalLevels','auto')]:
    proc = subprocess.run(['dotnet','Quality.Api.dll'],cwd=api,timeout=60,
                          env={**env,'Register__'+setting:value},capture_output=True,text=True)
    message=proc.stdout+proc.stderr
    if not proc.returncode or 'Register:'+setting not in message or 'FormatException' in message:
        raise AssertionError(f'Expected a clear startup refusal for {setting}')
print('PASS 7 invalid register settings refused before startup')
