#!/bin/bash
# pv.sh <part> [door] [doorpreview options...]: doorpreview.py with the part's model and interior filled in.
here="$(cd "$(dirname "$0")" && pwd)"; A="${SIVA_ASSETS:-$here/../../KSP&FreeIVA Assets}"
part=$1; shift; door=hatch; [[ $# -gt 0 && $1 != -* ]] && { door=$1; shift; }
read m i < <(python3 -c "import sys; sys.path.insert(0,'$here'); from parts import PARTS; print(*PARTS['$part'])")
exec python3 "$here/doorpreview.py" "$here/../configs/Doors/Squad/$part.cfg" --model "$A/$m" --iva "$A/$i" --door "$door" "$@"
