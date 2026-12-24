"""Read-only, source-fingerprinted PC game font metadata exporter.
Usage: python decode-measured-game-font.py INPUT_FONT OUTPUT_JSON
No installable font or raster-layout accuracy is implied.
"""
from pathlib import Path
import hashlib,json,struct,sys
PROFILES = {
 "6fbfe9eb226a7b8145082be83194788132edd2a801093ba21c75433ee12089c1": ("pitfall_harry",2148,86),
 "490d165e4d1778b3ce7155d2b939ed71647ef2ae8cdc912ce7af9c3d9c317176": ("systemfont",2145,83),
}
def decode(data):
 digest=hashlib.sha256(data).hexdigest()
 if digest not in PROFILES: raise ValueError("Unrecognized font profile; refusing inferred offsets")
 name,start,map_start=PROFILES[digest]
 if data.split(b"\0",1)[0].decode("ascii")!=name: raise ValueError("Resource name mismatch")
 # The declaration immediately before FontSize payload says 255 EFontCharacter instances.
 declaration=data.index(b"\0")+49
 if struct.unpack_from("<I",data,declaration)[0]!=255: raise ValueError("Character declaration mismatch")
 glyphs=[]
 for index in range(255):
  characterCode,reference=struct.unpack_from("<II",data,map_start+index*8)
  if characterCode!=index+1 or reference!=index+3: raise ValueError("Character reference map mismatch")
  offset=start+index*25
  if data[offset+24]!=0xB7: raise ValueError("Character terminator mismatch")
  u0,u1,row,page,leading,body,trailing=struct.unpack_from("<iiHHiii",data,offset)
  glyphs.append({"characterCode":characterCode,"serializedReferenceId":reference,
   "atlasXStart":u0,"atlasXEnd":u1,"atlasRow":row,"atlasPage":page,
   "leadingRaw":leading,"bodyRaw":body,"trailingRaw":trailing})
 tail=start+255*25
 common=struct.unpack_from("<8i",data,tail)
 capacity,count=struct.unpack_from("<II",data,tail+32)
 if tail+40+count*8!=len(data): raise ValueError("Pair-table boundary mismatch")
 pairs=[]
 for index in range(count):
  key,adjustment=struct.unpack_from("<Ii",data,tail+40+index*8)
  pairs.append({"packedKey":f"0x{key:08X}","keyLow16":key&65535,
                "keyHigh16":key>>16,"adjustment":adjustment})
 return {"schema":2,"name":name,"sha256":digest,"bytes":len(data),
  "status":"255 declared character records; native field widths matched; common metrics and pair-key correspondence pending",
  "glyphCount":255,"glyphs":glyphs,"commonRaw":common,
  "pairMapCapacityRaw":capacity,"pairCount":count,"pairAdjustments":pairs}
if __name__=="__main__":
 if len(sys.argv)!=3: raise SystemExit(__doc__)
 source,destination=map(Path,sys.argv[1:])
 if destination.exists(): raise SystemExit("Destination already exists; choose a new output file")
 result=decode(source.read_bytes())
 destination.write_text(json.dumps(result,indent=2),encoding="utf-8")
