#!/bin/bash
# Concepts with FLUX 3 Image Klein on the CPU (stable-diffusion.cpp), optionally guided by chosen game pictures.
#
# usage: gen_flux3.sh <out dir> <seed> <width> <height> "<prompt>" [count] [refs dir]
#   refs dir: pictures chosen with refs.py pick (each adds work: ~11 min per image without references,
#   several times longer with them on the CPU; seconds on a GPU).
# Weights (gated, the user accepted the FLUX Kommunity License): ~/.hermes/tools/sdcpp/models/flux3
#   model.safetensors, ae.safetensors, qwen3vl.safetensors (text encoder merged with merge_safetensors.py).
set -e
OUT=$1; SEED=$2; W=$3; H=$4; PROMPT=$5; COUNT=${6:-4}; REFS=$7
SD=${SDCPP:-$HOME/.hermes/tools/sdcpp}
mkdir -p "$OUT"
OUT=$(cd "$OUT" && pwd)
MOUNT=(); REFARGS=""
if [ -n "$REFS" ]; then
  REFS=$(cd "$REFS" && pwd)
  MOUNT=(-v "$REFS:/refs:ro")
  for f in "$REFS"/*.png; do REFARGS="$REFARGS -r /refs/$(basename "$f")"; done
  echo "references: $(ls "$REFS"/*.png | wc -l)" >&2
fi
for i in $(seq 0 $((COUNT - 1))); do
  s=$((SEED + i))
  docker run --rm -v "$SD:/sd:ro" "${MOUNT[@]}" -v "$OUT:/out" sdcpp-cpu sh -c "LD_LIBRARY_PATH=/sd/bin /sd/bin/sd-cli \
    --diffusion-model /sd/models/flux3/model.safetensors --llm /sd/models/flux3/qwen3vl.safetensors \
    --vae /sd/models/flux3/ae.safetensors --cfg-scale 1.0 --steps 16 \
    -W $W -H $H -s $s -t $(nproc) $REFARGS -p \"\$0\" -o /out/flux3_s$s.png" "$PROMPT"
  echo "$OUT/flux3_s$s.png"
done
