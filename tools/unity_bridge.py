"""Run something in the open Unity editor (PianoMR/Assets/PianoMR/Editor/AgentBridge.cs picks it up), instead of a
headless Unity, which can't open the project while the editor has it.

usage:
    python tools/unity_bridge.py --ping                       is the bridge there? (Unity version, scene, focus)
    python tools/unity_bridge.py [--refresh] --menu "PianoMR/Environments/Mrs Magic/Grass"
    python tools/unity_bridge.py [--refresh] --method PianoMR.EditorTools.MrsMagicGrass.Batch
    options: --timeout <seconds> (default 900)

--refresh imports changed files first (and recompiles changed scripts); a compile error is reported instead of running.
Prints what Unity logged while it ran; exits 0 when it ran without errors, 1 when it failed, 2 when Unity didn't answer.
Unity does less while it is in the background: if a request waits long, bring the editor to the front once.
"""
import argparse, json, os, sys, time, uuid

PROJECT = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), 'PianoMR')
DIR = os.path.join(PROJECT, 'Temp', 'AgentBridge')


def main():
    ap = argparse.ArgumentParser()
    g = ap.add_mutually_exclusive_group(required=True)
    g.add_argument('--ping', action='store_true')
    g.add_argument('--menu')
    g.add_argument('--method')
    ap.add_argument('--refresh', action='store_true')
    ap.add_argument('--timeout', type=float, default=900)
    a = ap.parse_args()

    if not os.path.exists(os.path.join(PROJECT, 'Temp', 'UnityLockfile')):
        sys.exit("Unity isn't open on PianoMR (no Temp/UnityLockfile): use a headless run instead.")
    if not os.path.exists(os.path.join(DIR, 'ready.txt')):
        sys.exit("The bridge isn't loaded yet: bring Unity to the front once so it compiles Editor/AgentBridge.cs.")

    rid = time.strftime('%Y%m%d-%H%M%S-') + uuid.uuid4().hex[:6]
    req = {'id': rid, 'menu': a.menu or '', 'method': a.method or '', 'refresh': a.refresh}
    tmp = os.path.join(DIR, f'.request-{rid}.tmp')
    with open(tmp, 'w', encoding='utf-8') as f: json.dump(req, f)
    os.replace(tmp, os.path.join(DIR, f'request-{rid}.json'))

    result = os.path.join(DIR, f'result-{rid}.json')
    start, said = time.time(), 0
    while not os.path.exists(result):
        waited = time.time() - start
        if waited > a.timeout:
            print(f'No answer from Unity after {a.timeout:.0f} s (request {rid} left in place).', flush=True)
            sys.exit(2)
        if waited - said >= 30:
            said = waited
            state = 'running it' if not os.path.exists(os.path.join(DIR, f'request-{rid}.json')) else 'not picked up yet (Unity in the background?)'
            print(f'... {waited:.0f} s, {state}', flush=True)
        time.sleep(0.5)
    time.sleep(0.1)
    with open(result, encoding='utf-8') as f: r = json.load(f)
    os.remove(result)
    for line in r.get('log') or []: print(line)
    print(f"--- {'ok' if r.get('ok') and not r.get('error') else 'FAILED'} in {r.get('seconds', 0):.1f} s"
          + (f": {r['error']}" if r.get('error') else ''))
    sys.exit(0 if r.get('ok') and not r.get('error') else 1)


if __name__ == '__main__':
    main()
