# Detection models

Official ONNX exports from [YOLOX](https://github.com/Megvii-BaseDetection/YOLOX) release `0.1.1rc0`, Apache License 2.0 ([LICENSE-YOLOX.txt](LICENSE-YOLOX.txt)). Trained on COCO (80 classes).

| File | Input | SHA-256 |
|---|---|---|
| `yolox_tiny.onnx` | 1×3×416×416 | `427cc366d34e27ff7a03e2899b5e3671425c262ea2291f88bb942bc1cc70b0f7` |
| `yolox_s.onnx` | 1×3×640×640 | `c5c2d13e59ae883e6af3b45daea64af4833a4951c92d116ec270d9ddbe998063` |

Input: BGR, 0–255, not normalized, image placed top-left and padded with 114. Output: `[1, anchors, 85]` = grid offsets, log sizes, objectness, 80 class scores.

These are general models. They are not trained on drone footage; a fine-tuned aerial model is planned.
