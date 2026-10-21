
extern alias baseline;
using System.Numerics;
using Gizmo86.Core.Models;
using ArchiveReader=baseline::Gizmo86.Core.Archives.ArcArchiveReader;
using BaselineReader=baseline::Gizmo86.Core.Models.CharacterRigReader;
int checks=0,bones=0,rigs=0;
void Check(bool ok,string text){checks++;if(!ok)throw new Exception(text);}
float[] Values(Matrix4x4 m)=>[m.M11,m.M12,m.M13,m.M14,m.M21,m.M22,m.M23,m.M24,m.M31,m.M32,m.M33,m.M34,m.M41,m.M42,m.M43,m.M44];
using var f=File.OpenRead(@"D:\Games\Pitfall - TLE\Game\data\characte.arc");var reader=new ArchiveReader(f);var archive=reader.Read("characte.arc");
foreach(var e in archive.Entries){using var stream=reader.OpenEntry(e);using var mem=new MemoryStream();stream.CopyTo(mem);byte[] bytes=mem.ToArray();var old=BaselineReader.Read(bytes);var current=CharacterRigReader.Read(bytes);
 Check(old.Name==current.Name&&old.Bones.Count==current.Bones.Count&&old.TrailingByteCount==current.TrailingByteCount,"rig metadata");
 for(int i=0;i<current.Bones.Count;i++){var a=old.Bones[i];var b=current.Bones[i];Check(a.Name.TrimStart('?')==b.Name&&!b.Name.StartsWith('?'),"canonical bone name");Check(a.Index==b.Index&&a.ParentIndex==b.ParentIndex&&a.Children.SequenceEqual(b.Children),"hierarchy");Check(a.RestPosition==b.RestPosition&&a.RestRotation==b.RestRotation&&a.TransformFlags==b.TransformFlags,"reference channels");
 var product=Values(b.ReferenceMatrix*b.InverseReferenceMatrix);var rotation=Values(Matrix4x4.CreateFromQuaternion(b.RestRotation));var stored=Values(b.ReferenceMatrix);
 for(int j=0;j<16;j++){Check(float.IsFinite(stored[j])&&Math.Abs(product[j]-(j%5==0?1:0))<1e-5f,"stored matrices inverse");Check(Math.Abs(stored[j]-rotation[j])<1e-5f,"stored matrix agrees with reference quaternion");}bones++;}
 rigs++;
}
// Synthetic packed record: two asymmetric matrices prove exact offsets and values,
// rather than merely recognizing identity matrices in real roots.
using var buffer=new MemoryStream();using(var w=new BinaryWriter(buffer,System.Text.Encoding.ASCII,true)){
 void Z(string s){w.Write(System.Text.Encoding.ASCII.GetBytes(s));w.Write((byte)0);}
 Z("fixture");w.Write(1);w.Write(-1);w.Write(0);for(int i=0;i<3;i++)w.Write((float)i);w.Write(0f);w.Write(0f);w.Write(0f);w.Write(1f);w.Write((byte)7);for(int i=0;i<32;i++)w.Write((float)(100+i));Z("Root");}
var fixture=CharacterRigReader.Read(buffer.ToArray()).Bones[0];Check(fixture.Name=="Root"&&fixture.TransformFlags==7,"packed fixture name and flags");Check(fixture.ReferenceMatrix.M11==100&&fixture.ReferenceMatrix.M44==115&&fixture.InverseReferenceMatrix.M11==116&&fixture.InverseReferenceMatrix.M44==131,"exact matrix offsets and values");
Console.WriteLine($"PASS: {checks} parser assertions; {rigs} rigs; {bones} bones; packed matrix fixture");
