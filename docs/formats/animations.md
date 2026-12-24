# PC animation clips

**Status:** Gizmo's Text tab reads the PC `animatio.arc` envelope and decodes
rotation, scale and translation channel references/tracks. It presents data for
inspection; it does not claim the stored event IDs are understood or that a
clip is valid for every rig. Hex and raw export preserve the original bytes.

## Stored envelope

Source: installed PC `<local-path> - TLE\Game\data\animatio.arc`, read-only.
All **1,518** clips passed the bounded reader and channel decoder.

```text
char[]       clip name                  ASCII, NUL-terminated
uint32       header value               meaning unresolved
float32      header value               meaning unresolved
int32        bone channel count
repeat count times:
  int32[3]   rotation, scale, translation channel references
float32      duration candidate
int32        float-table word count
uint32[]     float table                interpreted as float32 per channel
int32        compressed bit count
uint32[]     compressed words           ceil(bitCount / 32)
byte[31]     info fields                vector, flags and vector4
int32        event count
event[80]    matrix, bone, int32 time index, resource ID, type ID
byte[]       any trailing bytes         counted, not consumed by known fields
```

Zero channel references mean absent. Positive references index the float table;
negative references identify a bit offset in the packed channel stream. The
decoder reconstructs quaternion tracks and quantized vector tracks. The Text
view shows stored reference numbers, track headers and up to three sample keys
per track; if a track has more, it reports how many keys were omitted. The
channel row view is capped at 256, and the event view at 64. In this corpus the
largest clip has 122 channel rows and 45 events, so all rows and events are
shown.

The model inspector's **Frames** column and seek controls use the decoded preview
timeline (`maximum decoded key tick + 1`). Each displayed frame number maps to one
timeline tick, so frame 1 is tick 0 and frame N is tick N−1. This is the exact
frame count of Gizmo's deterministic preview timeline; it is not a verified count
of native game render frames. Playback now uses the clip's stored duration field
when it is finite and between 0 and 60 seconds; only clips outside that range fall
back to a 30-tick-per-second estimate. The stored field remains a candidate rather
than a universally verified runtime duration, but it avoids treating high-resolution
key timestamps as 30-Hz frames. For example, `SpiderAmbAnimWalkStraightSlow040ft`
stores 1.183 seconds while its 738-tick key span would be incorrectly previewed as
24.6 seconds at 30 ticks per second. No gameplay timing capture was used for that
comparison.

Each 80-byte event has a stored 4x4 matrix, bone index, integer time index, resource ID and
type ID. Text now prints the complete matrix and these values, while leaving the
resource/type semantics unresolved. The duration is labelled a candidate; the
header and info fields with unknown engine meanings remain so labelled. The
event index's conversion to seconds is unverified. In the PC archive all
2,013 event indices across 557 clips are nonnegative integers from 0 to 10,696.
The [PogoStilt sequences](../PC-POGOSTILT-RESEARCH.md#riding-animation-events) show the same
up, near-ground, and down pattern repeating at regular integer intervals.

## Validation and limits

A read-only corpus pass successfully rendered the channel view for all 1,518
clips. That confirms this parser's supported PC record/channel shapes, not
behavior in the game. Rig mapping, interpolation/runtime semantics, event
effects and preview accuracy are separate questions documented with the
animation-preview work.
