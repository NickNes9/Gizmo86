import json,hashlib,collections
from pathlib import Path
inventory=json.loads(Path('stage2-install-inventory.json').read_text())
index=collections.defaultdict(list)
for item in inventory['Items']: index[(item['Length'],item['Sha256'])].append(item['Id'])
root=Path('C:/Users/Nick/Downloads/Sort/PITFALL/PC')
matches=[]; unmatched=[]; total=0
for f in root.rglob('*'):
    if not f.is_file(): continue
    total+=1; size=f.stat().st_size
    with f.open('rb') as stream: digest=hashlib.file_digest(stream,'sha256').hexdigest()
    ids=index.get((size,digest),[])
    row={'reference':f.relative_to(root).as_posix(),'length':size,'sha256':digest,'installedIds':ids}
    (matches if ids else unmatched).append(row)
out={'referenceRoot':str(root),'comparison':'exact SHA256 and length only; byte identity does not prove semantic relationships',
     'files':total,'matchingReferenceFiles':len(matches),'unmatchedReferenceFiles':len(unmatched),
     'uniqueInstalledItemsMatched':len({i for r in matches for i in r['installedIds']}),'matches':matches,'unmatched':unmatched}
Path('stage2-collection-comparison.json').write_text(json.dumps(out,indent=2),encoding='utf-8')
print({k:v for k,v in out.items() if k not in ('matches','unmatched')})
