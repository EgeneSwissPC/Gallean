#!/bin/bash
# Concept images on the CPU: compressed FLUX.1-schnell (Q4_0 GGUF, T5 Q4_K) with stable-diffusion.cpp.
# The user's rule: when concepts are made locally (no rented GPU), use this compressed FLUX.
#
# usage: gen_cpu.sh <out dir> <seed> <width> <height> "<prompt>" [count]
#
# Setup (once, ~10 GB in ~/.hermes/tools/sdcpp):
#   bin/     stable-diffusion.cpp release build (sd-cli + libs); it needs glibc 2.43, newer than the host,
#            so it runs in the sdcpp-cpu image (ubuntu:26.04 + libgomp1, Dockerfile in image/)
#   models/  from huggingface second-state/FLUX.1-schnell-GGUF (not gated):
#            flux1-schnell-Q4_0.gguf, t5xxl-Q4_K.gguf, clip_l.safetensors, ae.safetensors
# Memory: about 10 GB while generating (fits in 15 GB). With more RAM, Q8_0 files look closer to full FLUX.
set -e
OUT=$1; SEED=$2; W=$3; H=$4; PROMPT=$5; COUNT=${6:-4}
SD=${SDCPP:-$HOME/.hermes/tools/sdcpp}
MODEL=${FLUX_GGUF:-flux1-schnell-Q4_0.gguf}
T5=${T5_GGUF:-t5xxl-Q4_K.gguf}
mkdir -p "$OUT"
OUT=$(cd "$OUT" && pwd)
for i in $(seq 0 $((COUNT - 1))); do
  s=$((SEED + i))
  docker run --rm -v "$SD:/sd:ro" -v "$OUT:/out" sdcpp-cpu sh -c "LD_LIBRARY_PATH=/sd/bin /sd/bin/sd-cli \
    --diffusion-model /sd/models/$MODEL --t5xxl /sd/models/$T5 --clip_l /sd/models/clip_l.safetensors \
    --vae /sd/models/ae.safetensors --cfg-scale 1.0 --sampling-method euler --steps 4 \
    -W $W -H $H -s $s -t $(nproc) -p \"\$0\" -o /out/cpu_s$s.png" "$PROMPT"
  echo "$OUT/cpu_s$s.png"
done
