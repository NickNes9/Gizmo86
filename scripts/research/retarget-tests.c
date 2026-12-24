
static int checks;
static void check(int ok, const char *name) { ++checks; if (!ok) { fprintf(stderr,"FAIL: %s\n",name); exit(1); } }
static void near3(const float *a,const float *b,const char *name) { for(int i=0;i<3;++i) check(fabsf(a[i]-b[i])<0.0001f,name); }
static void nearq(const float *a,const float *b,const char *name) { float dot=0; for(int i=0;i<4;++i) dot+=a[i]*b[i]; check(fabsf(fabsf(dot)-1)<0.0001f,name); }
static void axis(float *q,int axis,float rad) { memset(q,0,16); q[axis]=sinf(rad/2);q[3]=cosf(rad/2); }
static void neutral(BYTE *pose,int n) { memset(pose,0,n*BRIDGE_POSE_STRIDE);for(int i=0;i<n;++i){float *f=(float *)(pose+i*BRIDGE_POSE_STRIDE);f[3]=f[8]=f[9]=f[10]=1;*(uint32_t *)(pose+i*BRIDGE_POSE_STRIDE+0x1C)=7u;} }
static void setup(int ns,int nt) { memset(&bridge_retarget_profile,0,sizeof(bridge_retarget_profile)); BridgeRetargetProfile *p=&bridge_retarget_profile;p->sourceBoneCount=ns;p->targetBoneCount=nt;for(int i=0;i<ns;++i)p->sourceBones[i].parentIndex=i-1;for(int i=0;i<nt;++i)p->targetBones[i].parentIndex=i-1; }
static void map(int s,int t) {BridgeRetargetProfile *p=&bridge_retarget_profile;BridgeRetargetEntry *e=&p->entries[p->mappingCount++];e->sourceIndex=s;e->targetIndex=t;e->translationScale=1;}
 static void contact_identity(float *matrix, float x, float y, float z) {
   memset(matrix,0,16*sizeof(float));matrix[0]=matrix[5]=matrix[10]=matrix[15]=1;
   matrix[12]=x;matrix[13]=y;matrix[14]=z;
 }
 static void contact_make_point(BridgeRetargetContactPoint *point, uint16_t bone) {
   memset(point,0,sizeof(*point));point->boneIndices[0]=bone;point->weights[0]=255;
 }
 static void palette_translation_tests(void) {
   BridgeRetargetMatrix palette[2], before[2];
   BridgeRetargetMatrixIdentity(&palette[0]);BridgeRetargetMatrixIdentity(&palette[1]);
   palette[0].value[3][0]=1;palette[0].value[3][1]=2;palette[0].value[3][2]=3;
   palette[1].value[3][0]=-4;palette[1].value[3][1]=5;palette[1].value[3][2]=-6;
   memcpy(before,palette,sizeof(palette));
   const float delta[3]={.25f,-.5f,1.25f};
   check(BridgeRetargetApplyPaletteTranslation(palette,2,delta),"pelvis anchor translates the full target palette");
   for(int bone=0;bone<2;++bone) {
     for(int row=0;row<3;++row)for(int col=0;col<3;++col)
       check(palette[bone].value[row][col]==before[bone].value[row][col],"palette anchor leaves every bone rotation and scale unchanged");
     for(int axis=0;axis<3;++axis)
       check(fabsf(palette[bone].value[3][axis]-(before[bone].value[3][axis]+delta[axis]))<1e-6f,
         "palette anchor applies the same world delta to each bone");
   }
   float bad[3]={0,NAN,0};memcpy(before,palette,sizeof(palette));
   check(!BridgeRetargetApplyPaletteTranslation(palette,2,bad),"nonfinite anchor delta is rejected");
   check(memcmp(before,palette,sizeof(palette))==0,"rejected anchor leaves palette unchanged");
}
static void dynamic_ground_contact_tests(void) {
   float weightedPalette[32], weightedPoint[3];BridgeRetargetContactPoint weighted;
   contact_identity(weightedPalette,0,0,0);contact_identity(weightedPalette+16,2,0,0);
   memset(&weighted,0,sizeof(weighted));weighted.position[0]=1;
   weighted.boneIndices[0]=0;weighted.boneIndices[1]=1;
   weighted.weights[0]=128;weighted.weights[1]=127;
   check(BridgeRetargetSkinnedContactPoint((DWORD)(uintptr_t)weightedPalette,2,&weighted,weightedPoint),"weighted mesh point transforms");
   check(fabsf(weightedPoint[0]-(1.0f+2.0f*127.0f/255.0f))<0.0001f,"contact point uses normalized byte skin weights");

   setup(1,1);
   BridgeRetargetProfile *profile=&bridge_retarget_profile;
   profile->dynamicGroundContactEnabled=TRUE;
   profile->sourceBones[0].flags=BRIDGE_RETARGET_BONE_ROOT_MOTION;
   profile->sourceBones[0].position[2]=1.0f;
   profile->sourceGroundPlaneOffsetZ=-1.0f;
   for(int i=0;i<4;++i)contact_make_point(&profile->contactPoints[i],0);
   BridgeRetargetMatrix actorMatrix;BridgeRetargetMatrixIdentity(&actorMatrix);
   float sourcePalette[16],targetPalette[16];
   contact_identity(sourcePalette,0,0,0);
   memset(&bridge_ground_contact_history,0,sizeof(bridge_ground_contact_history));
   testTick=100;
   contact_identity(targetPalette,.25f,-.4f,.2f);
   check(!BridgeRetargetApplyDynamicGroundContact(0x1234,1,(DWORD)(uintptr_t)sourcePalette,
       (DWORD)(uintptr_t)targetPalette,(DWORD)(uintptr_t)&actorMatrix),"first sample establishes ground without correction");
   check(fabsf(targetPalette[14]-.2f)<0.0001f,"first sample preserves original target palette");
   for(DWORD frame=2;frame<=5;++frame){
     testTick+=16;contact_identity(targetPalette,.25f,-.4f,.2f);
     check(BridgeRetargetApplyDynamicGroundContact(0x1234,frame,(DWORD)(uintptr_t)sourcePalette,
       (DWORD)(uintptr_t)targetPalette,(DWORD)(uintptr_t)&actorMatrix),"stable grounded sole enables correction");
     if(frame==2)check(fabsf(targetPalette[14]-.1466667f)<0.0001f,"ground contact displacement ramps in over 60ms");
   }
   check(fabsf(targetPalette[14])<0.0001f,"grounded target sole aligns with Harry's weighted sole");
   check(fabsf(targetPalette[12]-.25f)<0.0001f&&fabsf(targetPalette[13]+.4f)<0.0001f,
     "sole contact preserves horizontal target placement");

   sourcePalette[14]=1.0f;
   for(DWORD frame=6;frame<=9;++frame){
     testTick+=16;contact_identity(targetPalette,.25f,-.4f,.2f);
     BridgeRetargetApplyDynamicGroundContact(0x1234,frame,(DWORD)(uintptr_t)sourcePalette,
       (DWORD)(uintptr_t)targetPalette,(DWORD)(uintptr_t)&actorMatrix);
     if(frame==6)check(fabsf(targetPalette[14]-.0533333f)<0.0001f,"airborne correction fades out instead of snapping");
   }
   check(fabsf(targetPalette[14]-.2f)<0.0001f,"airborne pose releases foot correction after smooth fade");
   check(fabsf(targetPalette[12]-.25f)<0.0001f&&fabsf(targetPalette[13]+.4f)<0.0001f,
     "airborne contact release preserves horizontal target placement");

   memset(&bridge_ground_contact_history,0,sizeof(bridge_ground_contact_history));
   sourcePalette[12]=sourcePalette[14]=0;testTick=100;
   for(DWORD frame=1;frame<=5;++frame){
     if(frame>1)testTick+=16;contact_identity(targetPalette,0,0,.2f);
     BridgeRetargetApplyDynamicGroundContact(0x5678,frame,(DWORD)(uintptr_t)sourcePalette,
       (DWORD)(uintptr_t)targetPalette,(DWORD)(uintptr_t)&actorMatrix);
   }
   check(fabsf(targetPalette[14])<0.0001f,"second grounded actor reaches support correction");
   for(DWORD frame=6;frame<=9;++frame){
     testTick+=16;sourcePalette[12]+=.1f;contact_identity(targetPalette,0,0,.2f);
     BridgeRetargetApplyDynamicGroundContact(0x5678,frame,(DWORD)(uintptr_t)sourcePalette,
       (DWORD)(uintptr_t)targetPalette,(DWORD)(uintptr_t)&actorMatrix);
   }
   check(fabsf(targetPalette[14]-.2f)<0.0001f,"moving foot releases ground correction after smooth fade");

 }
int main(int argc, char **argv) {
 BridgeRetargetProfile *p=&bridge_retarget_profile;
 BYTE src[8*BRIDGE_POSE_STRIDE],dst[8*BRIDGE_POSE_STRIDE];
 setup(4,4);neutral(src,4);for(int i=0;i<4;++i){map(i,i);axis((float *)(src+i*BRIDGE_POSE_STRIDE),i%3,0.13f*(i+1));}
 check(BridgeRetargetBuildNativeTargetPose(src,dst),"identical hierarchy accepted");for(int i=0;i<4;++i)nearq((float *)(src+i*48),(float *)(dst+i*48),"identity local orientation transfer");
 p->sourceBones[0].flags=BRIDGE_RETARGET_BONE_FIXED_ROOT;
 *(float *)(src+16)=999;*(float *)(src+32)=7;
 check(BridgeRetargetBuildNativeTargetPose(src,dst),"fixed root accepted");check(fabsf(*(float *)(dst+16))<1e-6f&&fabsf(*(float *)(dst+32)-1)<1e-6f,"fixed root ignores unanimated translation and scale");
 p->sourceBones[0].flags=0;*(float *)(src+16)=0;*(float *)(src+32)=1;
 /* Version 3 preserves root animation relative to Harry's neutral idle root pose. */
 setup(2,2);neutral(src,2);map(0,0);map(1,1);
 p->rootMotionEnabled=TRUE;p->sourceBones[0].flags=BRIDGE_RETARGET_BONE_FIXED_ROOT|BRIDGE_RETARGET_BONE_ROOT_MOTION;
 axis(p->sourceRootNeutralRotation,2,.7f);p->sourceRootNeutralTranslation[0]=1;p->sourceRootNeutralTranslation[1]=2;p->sourceRootNeutralTranslation[2]=3;
 float rootDelta[4],rootPose[4];axis(rootDelta,0,.4f);BridgeRetargetQuaternionMultiply(p->sourceRootNeutralRotation,rootDelta,rootPose);
 memcpy(src,rootPose,16);*(float *)(src+16)=1.25f;*(float *)(src+20)=1.5f;*(float *)(src+24)=3.75f;
 p->entries[0].translationScale=2.0f;
 check(BridgeRetargetBuildNativeTargetPose(src,dst),"animated root pose accepted");nearq((float *)dst,rootDelta,"root rotation is made relative to idle neutral");
 float rootTranslation[3]={.5f,-1.0f,1.5f};near3((float *)(dst+16),rootTranslation,"root displacement is neutral-subtracted and stature-scaled");
 neutral(src,2);axis((float *)src,1,.9f);*(float *)(src+16)=99;*(uint32_t *)(src+0x1C)=0;
 check(BridgeRetargetBuildNativeTargetPose(src,dst),"inactive animated root accepted");
 float identity[4]={0,0,0,1},zeroTranslation[3]={0,0,0};nearq((float *)dst,identity,"inactive root rotation remains fixed");near3((float *)(dst+16),zeroTranslation,"inactive root translation remains fixed");
 p->rootMotionEnabled=FALSE;
 /* The runtime component mask is authoritative, including stale/nonfinite bytes. */
 setup(1,1);map(0,0);neutral(src,1);float *inactive=(float *)src;
 inactive[0]=NAN;inactive[4]=NAN;inactive[8]=NAN;*(uint32_t *)(src+0x1C)=0;
 check(BridgeRetargetBuildNativeTargetPose(src,dst),"inactive nonfinite channels ignored");
 check(fabsf(*(float *)(dst+12)-1)<1e-6f&&fabsf(*(float *)(dst+16))<1e-6f&&fabsf(*(float *)(dst+32)-1)<1e-6f,"inactive components become neutral locals");
 inactive[0]=inactive[1]=inactive[2]=0;inactive[3]=1;inactive[4]=2;inactive[5]=3;inactive[6]=4;*(uint32_t *)(src+0x1C)=1;
 check(BridgeRetargetBuildNativeTargetPose(src,dst),"translation-only source accepted");
 check(fabsf(*(float *)(dst+16)-2)<1e-6f&&fabsf(*(float *)(dst+20)-3)<1e-6f&&fabsf(*(float *)(dst+24)-4)<1e-6f&&fabsf(*(float *)(dst+32)-1)<1e-6f,"translation mask does not activate stale scale");
 setup(4,4);neutral(src,4);for(int i=0;i<4;++i){map(i,i);axis((float *)(src+i*BRIDGE_POSE_STRIDE),i%3,0.13f*(i+1));}
 /* Arbitrary reference quaternions must not be treated as animation axes. */
 axis(p->targetBones[1].rotation,2,1.57f);p->targetBones[2].position[0]=200;
 check(BridgeRetargetBuildNativeTargetPose(src,dst),"different bind metadata accepted");nearq((float *)(src+48),(float *)(dst+48),"model-space deltas independent of stored reference quaternion");check(fabsf(*(float *)(dst+48+16))<1e-6f,"no source-pivot translation leakage");
 /* Positional animation must follow the source parent before solving target local. */
 setup(3,2);neutral(src,3);map(0,0);map(2,1);axis((float *)(src+48),2,1.57079632679f);*(float *)(src+96+16)=1;
 check(BridgeRetargetBuildNativeTargetPose(src,dst),"mismatched-parent translation accepted");
 check(fabsf(*(float *)(dst+48+16))<0.0001f&&fabsf(*(float *)(dst+48+20)-1)<0.0001f,"source parent turns local X displacement into world Y");
 /* Source chain 0->1->2->3, target 0->1->2; target middle maps source 2. */
 setup(4,3);neutral(src,4);map(0,0);map(2,1);map(3,2);axis((float *)(src+48),0,0.4f);axis((float *)(src+96),1,0.5f);axis((float *)(src+144),2,0.6f);
 float expected[4];BridgeRetargetQuaternionMultiply((float *)(src+48),(float *)(src+96),expected);
 check(BridgeRetargetBuildNativeTargetPose(src,dst),"grouped hierarchy accepted");nearq((float *)(dst+48),expected,"omitted torso joints composed in parent-to-child Hamilton order");nearq((float *)(dst+96),(float *)(src+144),"descendant solved against target parent");
 /* Branch target parent maps a different source ancestor: global preservation. */
 p->sourceBones[3].parentIndex=1;
 check(BridgeRetargetBuildNativeTargetPose(src,dst),"mismatched branch accepted");float actual[4];BridgeRetargetQuaternionMultiply((float *)(dst+48),(float *)(dst+96),actual);BridgeRetargetQuaternionMultiply((float *)(src+48),(float *)(src+144),expected);nearq(actual,expected,"branch global orientation preserved despite different parent mapping");
 /* Facing is applied once at the placement root; it must not conjugate bone-local motion. */
 setup(3,3);neutral(src,3);map(0,0);map(1,1);map(2,2);
 axis((float *)src,0,0.2f);axis((float *)(src+48),1,0.7f);axis((float *)(src+96),2,0.4f);
 *(float *)(src+48+16)=1.0f;*(float *)(src+96+16)=0.5f;
 p->targetResourceKey=BRIDGE_STCLAIR_MODEL_KEY;p->sourceBones[0].flags=BRIDGE_RETARGET_BONE_FIXED_ROOT;
 p->targetBones[0].flags=BRIDGE_RETARGET_BONE_PLACEMENT_ROOT;
 check(BridgeRetargetBuildNativeTargetPose(src,dst),"facing-root pose accepted");float a[4];BridgeRetargetAlignment(a);
 nearq((float *)(src+48),(float *)(dst+48),"facing correction preserves child local rotation");
 nearq((float *)(src+96),(float *)(dst+96),"facing correction preserves grandchild local rotation");
 check(fabsf(*(float *)(dst+48+16)-1.0f)<1e-5f&&fabsf(*(float *)(dst+96+16)-0.5f)<1e-5f,"facing correction preserves local translations");
 BridgeRetargetPlaceRoot(dst);nearq((float *)dst,a,"facing correction is applied at the root");
 nearq((float *)(src+48),(float *)(dst+48),"root facing does not rewrite child rotation");
 /* Root rotation should pivot around the target pelvis, not swing that center around the feet. */
 setup(2,2);neutral(src,2);map(0,0);map(1,1);
 p->targetResourceKey=BRIDGE_STCLAIR_MODEL_KEY;p->targetBones[0].flags=BRIDGE_RETARGET_BONE_PLACEMENT_ROOT;
 p->targetBones[1].flags=BRIDGE_RETARGET_BONE_CENTER_PIVOT;
 p->targetBones[0].position[0]=.2f;p->targetBones[0].position[1]=-.1f;p->targetBones[0].position[2]=.4f;
 p->targetBones[1].position[0]=.7f;p->targetBones[1].position[1]=.9f;p->targetBones[1].position[2]=2.8f;
 float centerMotion[4],centerRoot[4],center[3],alignedCenter[3],turnedCenter[3],centerTravel[3]={.3f,-.4f,.2f},centerAlignedTravel[3],centerExpectedTranslation[3],centerActual[3],centerExpected[3];
 axis(centerMotion,0,.61f);memcpy(dst,centerMotion,16);memcpy(dst+16,centerTravel,12);
 BridgeRetargetAlignment(a);BridgeRetargetQuaternionMultiply(a,centerMotion,centerRoot);
 for(int j=0;j<3;++j)center[j]=p->targetBones[1].position[j]-p->targetBones[0].position[j];
 BridgeRetargetRotatePoint(a,center,alignedCenter);BridgeRetargetRotatePoint(centerRoot,center,turnedCenter);BridgeRetargetRotatePoint(a,centerTravel,centerAlignedTravel);
 BridgeRetargetPlaceRoot(dst);
 for(int j=0;j<3;++j){centerExpectedTranslation[j]=centerAlignedTravel[j]+alignedCenter[j]-turnedCenter[j];centerExpected[j]=p->targetBones[0].position[j]+alignedCenter[j]+centerAlignedTravel[j];}
 nearq((float *)dst,centerRoot,"center-pivot retarget keeps aligned root rotation");
 near3((float *)(dst+16),centerExpectedTranslation,"root receives pelvis-pivot compensation from target rig height");
 BridgeRetargetRotatePoint((float *)dst,center,centerActual);for(int j=0;j<3;++j)centerActual[j]+=p->targetBones[0].position[j]+((float *)(dst+16))[j];
 near3(centerActual,centerExpected,"animated pelvis remains on the translated center path during a flip");
 /* Foot-contact centroid, deliberately nonzero pivot exercises the sign/order. */
 setup(3,3);map(0,0);map(1,1);map(2,2);p->targetBones[2].parentIndex=0;p->sourceBones[2].parentIndex=0;
 p->targetBones[0].flags=BRIDGE_RETARGET_BONE_PLACEMENT_ROOT;p->targetBones[0].position[0]=7;p->targetBones[0].position[1]=8;p->targetBones[0].position[2]=9;
 for(int i=1;i<=2;++i){p->sourceBones[i].flags=p->targetBones[i].flags=BRIDGE_RETARGET_BONE_CONTACT;p->sourceBones[i].position[0]=i==1?-1:1;p->targetBones[i].position[0]=i==1?-2:2;p->sourceBones[i].position[2]=.125f;p->targetBones[i].position[1]=-.3f;}
 float offset[3];check(BridgeRetargetContactOffset(a,0,offset),"paired contact accepted");float ct[3]={0,-.3f,0},cs[3]={0,0,.125f},rel[3],rot[3];for(int j=0;j<3;++j)rel[j]=ct[j]-p->targetBones[0].position[j];BridgeRetargetRotatePoint(a,rel,rot);for(int j=0;j<3;++j)rot[j]+=p->targetBones[0].position[j]+offset[j];near3(rot,cs,"contact centroids coincide after pivot-aware root placement");
 p->targetResourceKey=BRIDGE_STCLAIR_MODEL_KEY;neutral(dst,3);BridgeRetargetPlaceRoot(dst);nearq((float *)dst,a,"root facing preserved");near3((float *)(dst+16),offset,"root receives full derived offset");
 /* Restore the previous root transform after the live candidate leaned during
    run/stop and worsened jumps: align the source delta and travel, then add the
    static bind-contact offset. */
 float motion[4],expectedRoot[4],sourceTravel[3]={.5f,-.7f,.25f},expectedTravel[3],alignedTravel[3];
 axis(motion,0,.43f);neutral(dst,3);memcpy(dst,motion,16);memcpy(dst+16,sourceTravel,12);
 BridgeRetargetPlaceRoot(dst);BridgeRetargetQuaternionMultiply(a,motion,expectedRoot);
 nearq((float *)dst,expectedRoot,"root animation uses prior facing/alignment order");
 BridgeRetargetRotatePoint(a,sourceTravel,alignedTravel);
 for(int j=0;j<3;++j)expectedTravel[j]=alignedTravel[j]+offset[j];
 near3((float *)(dst+16),expectedTravel,"root travel is aligned and fixed contact offset is added");
 p->sourceBones[2].flags=0;check(!BridgeRetargetContactOffset(a,0,offset),"one contact falls back");float zero[3]={0};near3(offset,zero,"missing contact adds no offset");p->sourceBones[2].flags=BRIDGE_RETARGET_BONE_CONTACT;memcpy(p->sourceBones[2].position,p->sourceBones[1].position,12);check(!BridgeRetargetContactOffset(a,0,offset),"degenerate contacts fall back");near3(offset,zero,"degenerate contact adds no offset");
 p->targetBones[0].parentIndex=2;neutral(src,3);check(!BridgeRetargetBuildNativeTargetPose(src,dst),"hierarchy cycle rejected");
 palette_translation_tests();
 dynamic_ground_contact_tests();
 if(argc>1) {
   FILE *f=fopen(argv[1],"rb");check(f!=NULL,"real packet opened");BridgeRetargetHeader h;check(fread(&h,sizeof(h),1,f)==1,"real header read");
   memset(p,0,sizeof(*p));p->sourceBoneCount=h.sourceBoneCount;p->targetBoneCount=h.targetBoneCount;p->mappingCount=h.mappingCount;p->targetResourceKey=h.targetResourceKey;p->version=h.version;
   check(p->sourceBoneCount<=128&&p->targetBoneCount<=128&&p->mappingCount<=128,"real packet bounded");
   check(fread(p->entries,sizeof(BridgeRetargetEntry),p->mappingCount,f)==p->mappingCount,"real mappings read");
   check(fread(p->sourceBones,sizeof(BridgeRetargetBone),p->sourceBoneCount,f)==p->sourceBoneCount,"real source rig read");
   check(fread(p->targetBones,sizeof(BridgeRetargetBone),p->targetBoneCount,f)==p->targetBoneCount,"real target rig read");
   if(h.version>=BRIDGE_RETARGET_ROOT_MOTION_VERSION){
     check(fread(p->sourceRootNeutralRotation,sizeof(p->sourceRootNeutralRotation),1,f)==1,"real root neutral rotation read");
     check(fread(p->sourceRootNeutralTranslation,sizeof(p->sourceRootNeutralTranslation),1,f)==1,"real root neutral translation read");
     p->rootMotionEnabled=TRUE;
   }
   if(h.version>=BRIDGE_RETARGET_GROUND_CONTACT_VERSION){
     check(fread(&p->groundContactOffsetZ,sizeof(p->groundContactOffsetZ),1,f)==1,"real mesh ground-contact offset read");
     p->groundContactOffsetEnabled=TRUE;
   }   if(h.version>=BRIDGE_RETARGET_DYNAMIC_CONTACT_VERSION){
     check(fread(&p->sourceGroundPlaneOffsetZ,sizeof(p->sourceGroundPlaneOffsetZ),1,f)==1,"real source ground-plane offset read");
     check(fread(p->contactPoints,sizeof(BridgeRetargetContactPoint),BRIDGE_RETARGET_CONTACT_POINT_COUNT,f)==BRIDGE_RETARGET_CONTACT_POINT_COUNT,"real weighted sole anchors read");
     p->dynamicGroundContactEnabled=TRUE;
   }
   fclose(f);
   BYTE realSource[128*48],realTarget[128*48];neutral(realSource,p->sourceBoneCount);
   if(p->rootMotionEnabled){
     int root=-1;for(int i=0;i<p->sourceBoneCount;++i)if(p->sourceBones[i].flags&BRIDGE_RETARGET_BONE_ROOT_MOTION)root=i;
     check(root>=0,"real animated root present");
     memcpy(realSource+root*BRIDGE_POSE_STRIDE,p->sourceRootNeutralRotation,16);
     memcpy(realSource+root*BRIDGE_POSE_STRIDE+16,p->sourceRootNeutralTranslation,12);
     check(BridgeRetargetBuildNativeTargetPose(realSource,realTarget),"real neutral root-motion pose solves");
     float identity[4]={0,0,0,1},zero[3]={0,0,0};
     nearq((float *)(realTarget+root*BRIDGE_POSE_STRIDE),identity,"real idle root rotation becomes identity delta");
     near3((float *)(realTarget+root*BRIDGE_POSE_STRIDE+16),zero,"real idle root translation becomes zero delta");
   }
   check(BridgeRetargetBuildNativeTargetPose(realSource,realTarget),"real neutral pose solves");
   int placement=-1;for(int i=0;i<p->targetBoneCount;++i)if(p->targetBones[i].flags&BRIDGE_RETARGET_BONE_PLACEMENT_ROOT)placement=i;check(placement>=0,"real placement root present");
   if(p->targetResourceKey==BRIDGE_STCLAIR_MODEL_KEY){int centers=0;for(int i=0;i<p->targetBoneCount;++i)if(p->targetBones[i].flags&BRIDGE_RETARGET_BONE_CENTER_PIVOT){++centers;check(i!=placement,"StClair animation center is separate from its feet root");}check(centers==1,"real StClair profile identifies exactly one pelvis pivot");}
   BridgeRetargetAlignment(a);check(BridgeRetargetContactOffset(a,(uint16_t)placement,offset),"real paired toes solve");
   float measured[3];memcpy(measured,offset,12);if(p->targetResourceKey==BRIDGE_STCLAIR_MODEL_KEY){float stclair[3]={.3430754f,-.23906597f,-.00156583f};near3(offset,stclair,"native contact keeps toe-pivot horizontal alignment and uses measured mesh sole height");}
   BridgeRetargetPlaceRoot(realTarget);near3((float *)(realTarget+placement*48+16),measured,"real root applies derived placement");
   printf("real rig offset=(%.9f,%.9f,%.9f)\n",offset[0],offset[1],offset[2]);
 }
 printf("PASS: %d generic native retarget assertions\n",checks);return 0;
}
