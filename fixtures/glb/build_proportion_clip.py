"""Builds clip-other-proportions.glb, the skeleton-identity fixture for P01.

Run from the repository root:

    python fixtures/glb/build_proportion_clip.py

It is the rigged figure from build_rigged_figure.py with the same seventeen
bone names, the same hierarchy and the same two clips ("Arm raise" and "Step
forward"), but a left upper arm 5 cm longer: the left elbow (LeftLowerArm)
rests 0.33 m from the shoulder instead of 0.28 m. Its inverse bind matrices are rebuilt from that rest pose,
so the file is sound on its own. Bone names alone cannot tell it from
rigged-figure.glb; its skeleton fingerprint can, which is what a new binding
from another model is checked against. No shipped fixture is touched: this
script writes only its own file.
"""

import pathlib
import sys

HERE = pathlib.Path(__file__).parent
sys.path.insert(0, str(HERE))

import build_rigged_figure as figure  # noqa: E402


def main() -> None:
    output = HERE / "clip-other-proportions.glb"
    figure.SKELETON = [
        (name, parent, (0.33, 0.0, 0.0) if name == "LeftLowerArm" else translation, size)
        for name, parent, translation, size in figure.SKELETON
    ]
    figure.build(output, "Clip other proportions", with_clips=True)
    print(f"{output.name}: left upper arm 0.33 m")


if __name__ == "__main__":
    main()
