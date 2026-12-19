"""Builds clip-step-keys.glb, the STEP-interpolation fixture for the P00 playback baseline.

Run from the repository root:

    python fixtures/glb/build_step_clip.py

It is the rigged figure from build_rigged_figure.py carrying two clips whose
samplers use STEP interpolation, keyed at 0, 1 and 2 seconds with three
distinct values:

    "Step forward STEP"   the hips at +Z 0, 0.3 and 0.6 m, the same values as
                          "Step forward" in clip-arm-raise.glb
    "Arm raise STEP"      the left upper arm at 0, 45 and 90 degrees about Z,
                          the same values as "Arm raise", on a bone that is not
                          the root, so STEP is seen apart from root motion

glTF says a STEP sampler holds each key's value from that key's time until the
next key, so at exactly 1 s the value is the key at 1 s. The shipped
clip-arm-raise.glb is not touched: this script writes only its own file.
"""

import json
import pathlib
import struct
import sys

HERE = pathlib.Path(__file__).parent
sys.path.insert(0, str(HERE))

import build_rigged_figure as figure  # noqa: E402

STEP_CLIPS = [
    ("Step forward STEP", "Hips", "translation", [0.0, 1.0, 2.0], [
        (0.0, 0.95, 0.0),
        (0.0, 0.95, 0.3),
        (0.0, 0.95, 0.6),
    ]),
    ("Arm raise STEP", "LeftUpperArm", "rotation", [0.0, 1.0, 2.0], [
        (0.0, 0.0, 0.0, 1.0),
        (0.0, 0.0, 0.38268343, 0.92387953),   # 45 degrees about Z
        (0.0, 0.0, 0.70710678, 0.70710678),   # 90 degrees about Z
    ]),
]


def with_step_samplers(glb: bytes) -> bytes:
    """The same GLB with every animation sampler set to STEP and the JSON chunk re-padded."""
    json_length = struct.unpack_from("<I", glb, 12)[0]
    document = json.loads(glb[20:20 + json_length].decode("utf-8"))
    binary_chunk = glb[20 + json_length:]
    for animation in document["animations"]:
        for sampler in animation["samplers"]:
            sampler["interpolation"] = "STEP"
    json_chunk = figure.pad(json.dumps(document, separators=(",", ":")).encode("utf-8"), b" ")
    total = 12 + 8 + len(json_chunk) + len(binary_chunk)
    return (struct.pack("<III", 0x46546C67, 2, total)
            + struct.pack("<II", len(json_chunk), 0x4E4F534A) + json_chunk
            + binary_chunk)


def main() -> None:
    output = HERE / "clip-step-keys.glb"
    figure.CLIPS = STEP_CLIPS
    figure.build(output, "Clip step keys", with_clips=True)
    output.write_bytes(with_step_samplers(output.read_bytes()))
    print(f"{output.name}: every sampler set to STEP")


if __name__ == "__main__":
    main()
