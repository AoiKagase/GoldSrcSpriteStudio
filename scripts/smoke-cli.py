"""Run the built CLI against original synthetic fixtures and record real process results."""
from pathlib import Path
import hashlib,json,subprocess,tempfile,time,platform

root=Path(__file__).resolve().parent.parent
dotnet=root/'.tools/dotnet/dotnet.exe'
if not dotnet.exists(): dotnet='dotnet'
dll=root/'src/SpriteStudio.Cli/bin/Release/net10.0/SpriteStudio.Cli.dll'
fixtures=root/'artifacts/fixtures'
records=[]
def run(*args, expected=0):
    start=time.perf_counter()
    result=subprocess.run([str(dotnet),str(dll),*map(str,args)],capture_output=True,text=True,encoding='utf-8')
    elapsed=(time.perf_counter()-start)*1000
    safe_args=[str(arg.relative_to(root)) if isinstance(arg,Path) and arg.is_relative_to(root) else str(arg) for arg in args]
    assert result.returncode==expected,(safe_args,result.returncode)
    records.append({'args':safe_args,'exitCode':result.returncode,'elapsedMilliseconds':round(elapsed,2)})
    return result

before={p.name:hashlib.sha256(p.read_bytes()).hexdigest() for p in fixtures.glob('*.spr')}
with tempfile.TemporaryDirectory(prefix='cli-smoke-',dir=root/'artifacts') as temporary:
    out=Path(temporary)
    for name in ['normal','additive','index-alpha','alpha-test']:
        source=fixtures/f'{name}.spr'
        result=run('info',source,'--json')
        info=json.loads(result.stdout)
        assert info['version']==2 and len(info['frames'])==5
        assert not result.stderr
        result=run('validate',source,'--json')
        assert json.loads(result.stdout)['structuralValid'] is True
        assert not result.stderr
        run('export',source,'--all','--output-dir',out/name)
        assert len(list((out/name).glob('frame*.png')))==5
    result=run('info',fixtures/'performance-256x256x32.spr','--json')
    assert len(json.loads(result.stdout)['frames'])==32
    result=run('info',fixtures/'truncated.spr','--json',expected=1)
    assert not result.stdout and 'Truncated' in result.stderr
    result=run('info',expected=2)
    assert not result.stdout
    result=run('validate',fixtures/'truncated.spr','--json',expected=1)
    assert not result.stdout
    run('validate',expected=2)
    run('export',fixtures/'additive.spr','--frame','0','--output',out/'composite.png','--mode','composite','--background','#102030')
    pngBefore=hashlib.sha256((out/'composite.png').read_bytes()).hexdigest()
    run('export',fixtures/'additive.spr','--frame','0','--output',out/'composite.png',expected=1)
    assert hashlib.sha256((out/'composite.png').read_bytes()).hexdigest()==pngBefore
after={p.name:hashlib.sha256(p.read_bytes()).hexdigest() for p in fixtures.glob('*.spr')}
assert before==after
report={'platform':platform.platform(),'sourceHashesUnchanged':True,'existingPngPreserved':True,'checks':records}
(root/'artifacts/cli-smoke-results.json').write_text(json.dumps(report,indent=2,ensure_ascii=False),encoding='utf-8')
print(f'PASS: {len(records)} actual CLI invocations; 20 frame PNGs; input hashes unchanged.')
perf=next(x for x in records if 'performance-256x256x32.spr' in ' '.join(x['args']))
print(f'256x256x32 info, including process startup: {perf["elapsedMilliseconds"]} ms')
