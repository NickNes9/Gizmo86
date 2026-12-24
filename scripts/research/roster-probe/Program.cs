using System.Numerics;
using System.Buffers.Binary;
using System.Text.Json;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Models;
string fixtureRoot=Environment.GetEnvironmentVariable("GIZMO86_FIXTURE_ROOT")??throw new InvalidOperationException("Set GIZMO86_FIXTURE_ROOT to a PC game folder containing Game\\data.");
string path=Path.Combine(fixtureRoot,"Game","data","characte.arc");
using var file=File.OpenRead(path);var reader=new ArcArchiveReader(file);var archive=reader.Read("characte.arc");
CharacterRig Load(string name){var e=archive.Entries.Single(e=>e.Name==name);using var s=reader.OpenEntry(e);using var m=new MemoryStream();s.CopyTo(m);return CharacterRigReader.Read(m.ToArray());}
var tokens=new[]{"harry","nichol","nicol","mccall","micah","micay","chief","snbowler","mcallister","mole","native","stclair","pusca","shaman","snowbowl","spinja","bitten","bernard","explor","graham","pilot","hench","leech","renegade","bush"};
using var modelFile=File.OpenRead(Path.Combine(Path.GetDirectoryName(path)!, "models.arc"));
var modelReader=new ArcArchiveReader(modelFile);var models=modelReader.Read("models.arc");
File.WriteAllText(Path.Combine(AppContext.BaseDirectory,"model-keys.json"),JsonSerializer.Serialize(models.Entries.Select(e=>new{name=e.Name,key=e.StoredCrc.ToString("X8")})));
File.WriteAllText(Path.Combine(AppContext.BaseDirectory,"rig-keys.json"),JsonSerializer.Serialize(archive.Entries.Select(e=>new{name=e.Name,key=e.StoredCrc.ToString("X8")})));
var source=Load("Harry");var reports=new List<object>();
int rejectionChecks=0;
void Reject(CharacterRig rig) { try { AnimationRuntimeRetargetPacketBuilder.BuildForNativeRenderRig(0,source,rig); } catch(InvalidDataException) { rejectionChecks++;return; }throw new Exception("Unsafe placement metadata accepted: "+rig.Name); }
Reject(source with { Bones=source.Bones.Select(b=>b.Name=="?Bip01 L Toe0"?b with{Name="?MissingContact"}:b).ToArray() });
Reject(source with { Bones=source.Bones.Select(b=>b.Name=="?Bip01 Footsteps"?b with{Name="?Bip02"}:b).ToArray() });
Console.WriteLine($"PASS: {rejectionChecks} missing/ambiguous landmark rejections");
string output=Path.Combine(AppContext.BaseDirectory,"roster");Directory.CreateDirectory(output);
foreach(var entry in archive.Entries.Where(e=>tokens.Any(t=>e.Name.Contains(t,StringComparison.OrdinalIgnoreCase))&&!e.Name.Contains("Quickclaw",StringComparison.OrdinalIgnoreCase))){
 try {var rig=Load(entry.Name);if(rig.Bones.Count<15)continue;
 var bones=rig.Bones.Select(b=>new{b.Index,b.Name,b.ParentIndex,position=new[]{b.RestPosition.X,b.RestPosition.Y,b.RestPosition.Z}}).ToArray();
 byte[]? packet=null;string? error=null;try{packet=AnimationRuntimeRetargetPacketBuilder.BuildForNativeRenderRig(entry.Name=="StClair"?0x035980CAu:0u,source,rig);File.WriteAllBytes(Path.Combine(output,entry.Name+".gzrt"),packet);}catch(Exception ex){error=ex.Message;}
 int maps=packet==null?0:BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(16,2));var pairs=new List<object>();
 for(int i=0;i<maps;i++){int si=BinaryPrimitives.ReadUInt16LittleEndian(packet!.AsSpan(20+8*i,2));int ti=BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(22+8*i,2));pairs.Add(new{source=source.Bones[si].Name,target=rig.Bones[ti].Name});}
 var root=rig.Bones.Where(b=>b.Name.TrimStart('?').Equals("Bip01",StringComparison.OrdinalIgnoreCase)).Select(b=>b.Index).ToArray();
 var contacts=rig.Bones.Where(b=>b.Name.TrimStart('?') is "Bip01 L Toe0" or "Bip01 R Toe0").Select(b=>b.Name).ToArray();
 int flaggedRoots=0,flaggedContacts=0;if(packet!=null){int offset=20+maps*8+source.Bones.Count*32;for(int i=0;i<rig.Bones.Count;i++){int flags=BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(offset+i*32+2,2));if((flags&64)!=0)flaggedRoots++;if((flags&32)!=0)flaggedContacts++;}}
 reports.Add(new{flaggedRoots,flaggedContacts,name=entry.Name,rigKey=entry.StoredCrc.ToString("X8"),boneCount=rig.Bones.Count,maps,root,contacts,error,bones,pairs});Console.WriteLine($"{entry.Name,-30} bones={rig.Bones.Count,3} maps={maps,3} roots={root.Length} contacts={contacts.Length} {error}");
 }catch(Exception ex){Console.WriteLine($"{entry.Name}: {ex.Message}");}
}
File.WriteAllText(Path.Combine(output,"roster.json"),JsonSerializer.Serialize(reports,new JsonSerializerOptions{WriteIndented=true}));

var nicoleKeys=new HashSet<uint>{0x7BBEDDE3,0xC140A75E,0xFD2D7939,0x8A2A49AF,0x83C118D3,0xFA40BD20,0x68706640,0x0954D8DF};
if(args.Length>0){
 var profileResults=new List<object>();string packetDir=Path.Combine(output,"models");Directory.CreateDirectory(packetDir);
 foreach(var request in JsonDocument.Parse(File.ReadAllText(args[0])).RootElement.EnumerateArray()){
  string label=request.GetProperty("label").GetString()!, model=request.GetProperty("model").GetString()!, rigName=request.GetProperty("rig").GetString()!;
  var modelEntry=models.Entries.SingleOrDefault(e=>e.Name.Equals(model,StringComparison.OrdinalIgnoreCase));
  var rigEntry=archive.Entries.SingleOrDefault(e=>e.Name.Equals(rigName,StringComparison.OrdinalIgnoreCase));
  string? error=null,packetPath=null;int maps=0,boneCount=0;string? sourceName=null;
  if(modelEntry==null)error="No exact model archive entry";
  else if(rigEntry==null)error="No associated character rig";
  else try{
   sourceName=nicoleKeys.Contains(modelEntry.StoredCrc)?"nichole_AS_HARRY":"Harry";
   var selectedSource=Load(sourceName);var selectedTarget=Load(rigEntry.Name);boneCount=selectedTarget.Bones.Count;
   var packet=AnimationRuntimeRetargetPacketBuilder.BuildForNativeRenderRig(modelEntry.StoredCrc,selectedSource,selectedTarget);
   maps=BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(16,2));packetPath=Path.Combine(packetDir,model+".gzrt");File.WriteAllBytes(packetPath,packet);
  }catch(Exception ex){error=ex.Message;}
  profileResults.Add(new{label,model,modelKey=modelEntry?.StoredCrc.ToString("X8"),rig=rigName,rigKey=rigEntry?.StoredCrc.ToString("X8"),sourceName,boneCount,maps,error,packetPath});
 }
 File.WriteAllText(Path.Combine(output,"model-profiles.json"),JsonSerializer.Serialize(profileResults,new JsonSerializerOptions{WriteIndented=true}));
 Console.WriteLine($"Model profile records: {profileResults.Count}");
}

if(args.Length>0){
 var skinResults=new List<object>();
 foreach(var request in JsonDocument.Parse(File.ReadAllText(args[0])).RootElement.EnumerateArray()){
  string model=request.GetProperty("model").GetString()!,rigName=request.GetProperty("rig").GetString()!;
  var e=models.Entries.SingleOrDefault(e=>e.Name.Equals(model,StringComparison.OrdinalIgnoreCase));
  if(e==null||string.IsNullOrEmpty(rigName))continue;
  try {var rig=Load(rigName);using var stream=modelReader.OpenEntry(e);using var mem=new MemoryStream();stream.CopyTo(mem);byte[] bytes=mem.ToArray();
   var identity=ModelRigRetargeter.Retarget(bytes,rig,rig);
   bool exact=bytes.AsSpan().SequenceEqual(identity.Bytes);
   skinResults.Add(new{model,rig=rigName,sha256=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)),references=identity.ReferenceCount,changed=identity.ChangedReferenceCount,trailing=identity.UnparsedTrailingByteCount,byteExact=exact,error=(string?)null});
  }catch(Exception ex){skinResults.Add(new{model,rig=rigName,error=ex.Message});}
 }
 File.WriteAllText(Path.Combine(output,"native-skin-checks.json"),JsonSerializer.Serialize(skinResults,new JsonSerializerOptions{WriteIndented=true}));
 Console.WriteLine($"Original skin checks: {skinResults.Count}");
}

var rawRecords=new List<object>();
foreach(string name in new[]{"Harry","StClair","native_gen","chief"}){
 var e=archive.Entries.Single(e=>e.Name.Equals(name,StringComparison.OrdinalIgnoreCase));using var stream=reader.OpenEntry(e);using var br=new BinaryReader(stream);
 string Z(){var b=new List<byte>();byte x;while((x=br.ReadByte())!=0)b.Add(x);return System.Text.Encoding.ASCII.GetString(b.ToArray());}
 Z();int count=br.ReadInt32();
 for(int i=0;i<count;i++){int parent=br.ReadInt32(),children=br.ReadInt32();br.ReadBytes(children*4);byte[] transform=br.ReadBytes(156);string bone=Z();
  if(i<3||bone.EndsWith("L Toe0")){float[] unknownAligned=Enumerable.Range(0,31).Select(j=>BitConverter.ToSingle(transform,32+j*4)).ToArray();rawRecords.Add(new{rig=name,index=i,bone,parent,flags=transform[28],unknownHex=Convert.ToHexString(transform.AsSpan(29)),alignedFloats=unknownAligned.Select(v=>float.IsFinite(v)?v.ToString("R"):"nonfinite").ToArray()});}
 }
}
File.WriteAllText(Path.Combine(output,"unresolved-rig-records.json"),JsonSerializer.Serialize(rawRecords,new JsonSerializerOptions{WriteIndented=true}));

int layoutRigs=0,layoutBones=0,namesWithQuestion=0;float maxInverseError=0,maxRotationError=0;var layoutErrors=new List<string>();
foreach(var e in archive.Entries){try{
 using var raw=reader.OpenEntry(e);using var br=new BinaryReader(raw);
 string Z(){var b=new List<byte>();byte x;while((x=br.ReadByte())!=0)b.Add(x);return System.Text.Encoding.ASCII.GetString(b.ToArray());}
 string name=Z();int count=br.ReadInt32();var old=Load(e.Name);
 for(int i=0;i<count;i++){int parent=br.ReadInt32(),children=br.ReadInt32();var child=Enumerable.Range(0,children).Select(_=>br.ReadInt32()).ToArray();byte[] t=br.ReadBytes(157);string bn=Z();
  float F(int o)=>BitConverter.ToSingle(t,o);
  Matrix4x4 M(int o)=>new(F(o),F(o+4),F(o+8),F(o+12),F(o+16),F(o+20),F(o+24),F(o+28),F(o+32),F(o+36),F(o+40),F(o+44),F(o+48),F(o+52),F(o+56),F(o+60));
  var a=M(29);var b=M(93);var product=a*b;float[] V(Matrix4x4 m)=>new[]{m.M11,m.M12,m.M13,m.M14,m.M21,m.M22,m.M23,m.M24,m.M31,m.M32,m.M33,m.M34,m.M41,m.M42,m.M43,m.M44};
  float[] prod=V(product),am=V(a),qm=V(Matrix4x4.CreateFromQuaternion(old.Bones[i].RestRotation));for(int j=0;j<16;j++){maxInverseError=Math.Max(maxInverseError,Math.Abs(prod[j]-(j%5==0?1:0)));maxRotationError=Math.Max(maxRotationError,Math.Abs(am[j]-qm[j]));}
  if(parent!=old.Bones[i].ParentIndex||bn!=old.Bones[i].Name.TrimStart('?')||new Vector3(F(0),F(4),F(8))!=old.Bones[i].RestPosition||!child.SequenceEqual(old.Bones[i].Children))throw new Exception($"bone mismatch {i}");
  if(bn.StartsWith('?'))namesWithQuestion++;layoutBones++;
 }
 if(raw.Length-raw.Position!=old.TrailingByteCount)throw new Exception("trailing count mismatch");layoutRigs++;
}catch(Exception ex){layoutErrors.Add(e.Name+": "+ex.Message);}}
var layout=new{layoutRigs,layoutBones,namesWithQuestion,maxInverseError,maxRotationError,layoutErrors};
File.WriteAllText(Path.Combine(output,"rig-layout-validation.json"),JsonSerializer.Serialize(layout,new JsonSerializerOptions{WriteIndented=true}));Console.WriteLine(JsonSerializer.Serialize(layout));
