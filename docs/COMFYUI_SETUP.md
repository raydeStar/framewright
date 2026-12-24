# Set up ComfyUI for images and video

You only need this page to generate images or video on your own GPU. Planning, sketching, review, 3D scenes, and export work without it.

Framewright sends image and video jobs to your own ComfyUI and ships no models. Every node its workflows use is part of ComfyUI itself, so no custom nodes are needed, but ComfyUI must be recent enough to include the MiniMax H3 nodes. Put these files in the named folders under `ComfyUI/models`; you only need the files for the routes you turn on.

| File | Folder | Size (GB) | Used by |
| --- | --- | --- | --- |
| `qwen_image_2512_fp8_e4m3fn.safetensors` | `diffusion_models` | 19.0 | Text draft |
| `qwen_image_edit_2511_fp8_e4m3fn.safetensors` | `diffusion_models` | 19.0 | Reference draft, sketch draft, frame edit |
| `qwen_2.5_vl_7b_fp8_scaled.safetensors` | `text_encoders` | 8.7 | Every image route |
| `qwen_image_vae.safetensors` | `vae` | 0.2 | Every image route |
| `Wuli-Qwen-Image-2512-Turbo-LoRA-4steps-V1.0-bf16_ComfyUi.safetensors` | `loras/Qwen` | 1.1 | Text draft |
| `Qwen-Image-Edit-2511-Lightning-4steps-V1.0-bf16.safetensors` | `loras/Qwen` | 0.8 | Reference draft, sketch draft |
| `minimax_h3_fl2va_pruned_int8_convrot.safetensors` | `diffusion_models` | 19.5 | H3 video |
| `qwen3vl_32b_minimax_h3_nvfp4_awq.safetensors` | `text_encoders` | 14.6 | H3 video |
| `minimax_h3_video_vae_fp16.safetensors` | `vae` | 4.9 | H3 video |
| `minimax_h3_audio_vae_fp32.safetensors` | `vae` | 0.6 | Follow blockout motion (H3, optional; the node requires it though the take is silent) |

The image routes need about 49 GB and H3 video about 39 GB, plus 0.6 GB for the optional follow-motion route. **Test connection**, under **Settings**, asks ComfyUI, read-only, whether it has every node and model file each configured workflow uses, and names any missing file with the folder it belongs in. The video preflight runs the same check before a render is sent. To use other models, see the [workflow templates](../workflows/README.md).

**H3 has its own license.** The MIT License covers Framewright, not the MiniMax H3 files. MiniMax offers those under the [MiniMax H3 Community License](https://huggingface.co/MiniMaxAI/MiniMax-H3/blob/main/LICENSE). The version dated August 2, 2026 does not cover use in the European Union, the United Kingdom, South Korea, or the United States, and that includes the videos H3 makes. MiniMax takes [license applications](https://platform.minimax.io/h3-license) from those places. Read the current license before you download the files.

**Give H3 room on a GPU under 48 GB.** H3's models don't fit whole on a smaller card, so ComfyUI moves parts of them in and out, and it keeps some GPU memory free for the render itself. Start ComfyUI with `--reserve-vram 4` added to its launch command (in the portable build, at the end of the line in `run_nvidia_gpu.bat`). With less room, an H3 take can fill the card partway through and sit at one sampling step for many minutes, the GPU busy but drawing a fraction of its usual power. On a 24 GB card, `--reserve-vram 2` stalled two H3 Low takes, and `4` rendered the same take at ten seconds a step. Before each H3 render, the video preflight reads ComfyUI's settings (read-only) and says when the margin is too small. A render that goes quiet says "no update for N min", and after ten minutes a warning explains how to recover. Framewright never changes, stops, or restarts ComfyUI itself.

## Turn it on

Press **Settings** in Framewright, find **Image and video generation**, check the ComfyUI address, and switch on the routes you want. Every route starts switched off.
