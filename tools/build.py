#!/usr/bin/env python3
"""Build the SeamlessIVA plugin.

Usage: python3 tools/build.py            (KSP's Managed folder from config.local.json "kspRoot", or KSP_ROOT)
Output: build/SeamlessIVA.dll
"""
import os, subprocess, sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import localconfig

ROOT = Path(__file__).resolve().parents[1]
NAME = 'SeamlessIVA'


def ksp_root():
    cfg = localconfig.load(required=False)
    ksp = os.environ.get('KSP_ROOT') or cfg.get('kspRoot')
    if not ksp:
        sys.exit('Set KSP_ROOT or "kspRoot" in config.local.json (a KSP 1.12.5 folder containing KSP_x64_Data/Managed).')
    return Path(ksp).expanduser()


def mod_dll(name, *candidates):
    """A mod DLL to compile against (not shipped): the first of the candidates under kspRoot/GameData."""
    gamedata = ksp_root() / 'GameData'
    for c in candidates:
        p = gamedata / c
        if p.exists():
            return p
    hits = sorted(gamedata.rglob(name))
    if hits:
        return hits[0]
    bundled = ROOT / 'lib' / name
    if bundled.exists():
        return bundled
    sys.exit(f'{name} not found under {gamedata}: install FreeIVA (and Harmony) there, or point kspRoot at a KSP that has them.')


def ksp_managed():
    cfg = localconfig.load(required=False)
    ksp = os.environ.get('KSP_ROOT') or cfg.get('kspRoot')
    if not ksp:
        sys.exit('Set KSP_ROOT or "kspRoot" in config.local.json (a KSP 1.12.5 folder containing KSP_x64_Data/Managed).')
    managed = Path(ksp).expanduser() / 'KSP_x64_Data' / 'Managed'
    if not (managed / 'Assembly-CSharp.dll').exists():
        sys.exit(f'KSP assemblies not found in {managed}')
    return managed


def compiler():
    home = Path.home() / '.dotnet' / ('dotnet.exe' if os.name == 'nt' else 'dotnet')
    dotnet = os.environ.get('DOTNET') or (str(home) if home.exists() else 'dotnet')
    sdks = subprocess.check_output([dotnet, '--list-sdks'], text=True).strip().splitlines()
    version, base = sdks[-1].split(' ', 1)
    return dotnet, Path(base.strip('[]')) / version / 'Roslyn' / 'bincore' / 'csc.dll'


def sources():
    return [p for p in sorted((ROOT / 'src').rglob('*.cs')) if '/obj/' not in p.as_posix() and '/bin/' not in p.as_posix()]


def main():
    managed = ksp_managed()
    dotnet, csc = compiler()
    out = ROOT / 'build'
    out.mkdir(exist_ok=True)
    refs = [managed / f'{n}.dll' for n in ['mscorlib', 'System', 'System.Core', 'Assembly-CSharp', 'Assembly-CSharp-firstpass']]
    refs += sorted(managed.glob('UnityEngine*.dll'))
    # some installs (KSP Retooled, for one) replace the game's assemblies with ones built against .NET Standard 2.1:
    # the compiler then needs its facade to see their base types (Object, Enum, ValueType). Stock KSP has none.
    if (managed / 'netstandard.dll').exists():
        refs.append(managed / 'netstandard.dll')
        print(f'Note: building against {managed}, which has netstandard.dll (not stock KSP 1.12.5). '
              'Fine for this install; build releases against a stock one.')
    refs += [mod_dll('FreeIva.dll', 'FreeIva/Plugins/FreeIva.dll'), mod_dll('0Harmony.dll', '000_Harmony/0Harmony.dll')]
    args = ['/nostdlib+', '/nologo', '/langversion:9.0', '/target:library', '/optimize+',
            '/deterministic+', '/warnaserror-', '/nowarn:1591', f'/out:{out / (NAME + ".dll")}']
    args += [f'/reference:{r}' for r in refs]
    args += [str(s) for s in sources()]
    rsp = out / 'csc.rsp'
    rsp.write_text('\n'.join(f'"{a}"' for a in args) + '\n')
    result = subprocess.run([dotnet, str(csc), '/noconfig', f'@{rsp}'], cwd=ROOT, text=True, capture_output=True)
    lines = [l for l in (result.stdout + result.stderr).splitlines() if l.strip()]
    for l in lines:
        print(l.replace(str(ROOT) + os.sep, ''))
    if result.returncode != 0:
        sys.exit(f'Build failed: {sum(1 for l in lines if ": error " in l)} error(s).')
    print(f'Built build/{NAME}.dll ({len(sources())} source files).')


if __name__ == '__main__':
    main()
