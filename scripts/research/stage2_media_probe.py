from pathlib import Path
import json,wave,struct,collections,subprocess,hashlib
root=Path('D:/Games/Pitfall - TLE/Game/data')
rows=[]
for f in sorted((root/'Geb').glob('*.geb')):
    with f.open('rb') as stream: header=stream.read(44)
    with wave.open(str(f),'rb') as sound:
        pcmhash=hashlib.sha256(sound.readframes(sound.getnframes())).hexdigest()
        rows.append({'file':f.relative_to(root).as_posix(),'kind':'RIFF/WAVE PCM','channels':sound.getnchannels(),'sampleRate':sound.getframerate(),'sampleWidth':sound.getsampwidth(),'frames':sound.getnframes(),'pcmSha256':pcmhash,'riffLengthMatches':struct.unpack_from('<I',header,4)[0]+8==f.stat().st_size})
waveindex={x['file'].split('/')[-1].split('.')[0]:x for x in rows}
pcm_match=0; pcm_diff=0; wav_count=0; reference_errors=[]
for f in Path('C:/Users/Nick/Downloads/Sort/PITFALL/PC').rglob('*.wav'):
    wav_count+=1
    original=waveindex.get(f.stem.lower())
    if original:
        try:
            with wave.open(str(f),'rb') as sound:
                digest=hashlib.sha256(sound.readframes(sound.getnframes())).hexdigest()
                same=(sound.getnchannels(),sound.getframerate(),sound.getsampwidth(),digest)==(original['channels'],original['sampleRate'],original['sampleWidth'],original['pcmSha256'])
                pcm_match+=same; pcm_diff+=not same
        except (wave.Error,EOFError) as error:
            reference_errors.append({'file':str(f),'error':str(error),'length':f.stat().st_size})
for folder,extension in [('Dee','dee'),('smo','smo')]:
    for f in sorted((root/folder).glob('*.'+extension)):
        proc=subprocess.run(['ffprobe','-v','error','-show_streams','-show_format','-of','json',str(f)],capture_output=True,text=True)
        if proc.returncode: raise RuntimeError(proc.stderr)
        info=json.loads(proc.stdout)
        rows.append({'file':f.relative_to(root).as_posix(),'kind':'Bink','probe':info})
report={'root':str(root),'waveFiles':len(waveindex),'waveProperties':dict(collections.Counter(f"{x['channels']}ch/{x['sampleRate']}Hz/{x['sampleWidth']*8}bit" for x in rows if x['kind']=='RIFF/WAVE PCM')),
        'allRiffLengthsMatch':all(x['riffLengthMatches'] for x in rows if x['kind']=='RIFF/WAVE PCM'),
        'referenceWavs':wav_count,'referencePcmMatches':pcm_match,'referencePcmDifferences':pcm_diff,'referenceErrors':reference_errors,'binkFiles':sum(x['kind']=='Bink' for x in rows),'rows':rows}
Path('stage2-external-media.json').write_text(json.dumps(report,indent=2),encoding='utf-8')
print({k:v for k,v in report.items() if k!='rows'})
