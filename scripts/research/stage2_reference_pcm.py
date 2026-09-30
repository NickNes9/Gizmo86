from pathlib import Path
import json,wave,collections
f=Path('stage2-external-media.json');report=json.loads(f.read_text()); prefixes=0; equal=0; different=0; deltas=collections.Counter()
for row in report['rows']:
    if row['kind']!='RIFF/WAVE PCM': continue
    original=Path(report['root'])/row['file']; reference=Path('C:/Users/Nick/Downloads/Sort/PITFALL/PC/WAV')/(original.stem+'.wav')
    try:
        with wave.open(str(original)) as a,wave.open(str(reference)) as b:
            x=a.readframes(a.getnframes());y=b.readframes(b.getnframes())
            if a.getparams()[:3]!=b.getparams()[:3]: different+=1; continue
            if x==y: equal+=1
            elif x.startswith(y): prefixes+=1; deltas[len(x)-len(y)]+=1
            else: different+=1
    except (wave.Error,EOFError): pass
report['referencePcmPrefixComparison']={'equal':equal,'shorterExactPrefixes':prefixes,'otherDifferences':different,'missingBytesHistogram':dict(deltas)}
f.write_text(json.dumps(report,indent=2),encoding='utf-8');print(report['referencePcmPrefixComparison'])
