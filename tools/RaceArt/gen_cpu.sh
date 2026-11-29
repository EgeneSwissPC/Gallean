#!/bin/bash
# Concept images on the CPU: compressed FLUX.1-schnell (Q4_0 GGUF, T5 Q4_K) with stable-diffusion.cpp.
# Local concepts (no rented GPU). Full FLUX when RAM allows (>= 48 GB), else the compressed version.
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
# Full FLUX (bf16 safetensors + T5 fp16, ~32 GB RAM while generating) when the machine has the memory and
# the files; otherwise the compressed Q4 files (~10 GB). FLUX_GGUF / T5_GGUF override.
MEM_GB=$(awk '/MemTotal/ {print int($2 / 1048576)}' /proc/meminfo)
if [ "$MEM_GB" -ge 48 ] && [ -f "$SD/models/flux1-schnell.safetensors" ] && [ -f "$SD/models/t5xxl_fp16.safetensors" ]; then
  MODEL=${FLUX_GGUF:-flux1-schnell.safetensors}; T5=${T5_GGUF:-t5xxl_fp16.safetensors}
else
  MODEL=${FLUX_GGUF:-flux1-schnell-Q4_0.gguf}; T5=${T5_GGUF:-t5xxl-Q4_K.gguf}
fi
echo "concepts with $MODEL + $T5 (${MEM_GB} GB RAM)" >&2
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
