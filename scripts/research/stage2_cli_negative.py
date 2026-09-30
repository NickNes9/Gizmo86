from pathlib import Path
import json,subprocess,hashlib
export=Path('Gizmo86-stage2-final-raw-export'); target=export/'files/ReadMe.txt'; old=target.read_bytes()
cli='D:/AI/Projects/Gizmo86/src/Gizmo86.Cli/bin/Debug/net10.0/Gizmo86.Cli.dll'; game='D:/Games/Pitfall - TLE'
try:
    changed=bytes([old[0]^1])+old[1:]; target.write_bytes(changed)
    run=subprocess.run(['dotnet',cli,'inventory',game,'--verify',str(export.resolve())],capture_output=True,text=True)
    remained=target.read_bytes()==changed
    report={'exitCode':run.returncode,'tamperedFile':str(target.resolve()),'tamperedBytesLeftUntouched':remained,'stdout':run.stdout,'stderr':run.stderr}
    if run.returncode!=1 or not remained or 'MISMATCH ReadMe.txt' not in run.stdout: raise RuntimeError(report)
    Path('stage2-negative-verification.json').write_text(json.dumps(report,indent=2),encoding='utf-8')
    print(run.stdout)
finally:
    target.write_bytes(old)
    assert hashlib.sha256(target.read_bytes()).digest()==hashlib.sha256(old).digest()
