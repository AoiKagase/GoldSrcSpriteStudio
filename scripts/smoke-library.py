"""Exercise Phase 3 commands with original synthetic data; never record runtime paths."""
from pathlib import Path
import argparse,hashlib,json,os,struct,subprocess,tempfile

parser=argparse.ArgumentParser(description=__doc__)
parser.add_argument('--published',action='store_true')
parser.add_argument('--publish-root',default='artifacts/publish/phase03')
options=parser.parse_args()
root=Path(__file__).resolve().parent.parent
if options.published:
    command=[str(root/options.publish_root/'cli/SpriteStudio.Cli.exe')]
else:
    host=root/'.tools/dotnet/dotnet.exe'
    command=[str(host) if host.exists() else 'dotnet',str(root/'src/SpriteStudio.Cli/bin/Release/net10.0/SpriteStudio.Cli.dll')]
checks=0
def run(*args,expected=0):
    global checks
    result=subprocess.run(command+list(map(str,args)),capture_output=True,text=True,encoding='utf-8',errors='replace')
    if result.returncode!=expected:
        raise RuntimeError(f'{args[0]}: expected exit {expected}, actual {result.returncode}.')
    checks+=1
    return result

artifacts=root/'artifacts';artifacts.mkdir(exist_ok=True)
with tempfile.TemporaryDirectory(prefix='library-smoke-',dir=artifacts) as temporary:
    work=Path(temporary).resolve()
    assert work.is_relative_to(artifacts.resolve())
    inputs=work/'inputs';inputs.mkdir()
    before={}
    for name in ['normal','additive','index-alpha','alpha-test']:
        source=inputs/(name+'.spr');source.write_bytes((root/'artifacts/fixtures'/(name+'.spr')).read_bytes())
        before[name]=hashlib.sha256(source.read_bytes()).hexdigest()
        original=json.loads(run('info',source,'--json').stdout)
        sheet=work/(name+'-sheet')
        run('sheet-export',source,'--output-dir',sheet)
        run('sheet-export',source,'--output-dir',sheet,expected=1)
        output=work/(name+'-roundtrip.spr')
        run('sheet-import',sheet,'--output',output)
        actual=json.loads(run('info',output,'--json').stdout)
        for key in ['version','orientation','textureFormat','boundingRadius','maxWidth','maxHeight','beamLength','syncType','paletteCount','entryCount','groups','frames']:
            assert original[key]==actual[key],f'Metadata differs: {key}'
        run('export',source,'--frame','0','--output',work/(name+'.png'))
    batch=work/'batch'
    report=json.loads(run('batch-export',inputs,'--output-dir',batch,'--json').stdout)
    assert report['succeeded']==4 and report['failed']==0 and not report['canceled']
    for index,name in enumerate(sorted(before),1):
        assert (batch/f'item{index:05d}'/'frame0000.png').read_bytes()==(work/(name+'.png')).read_bytes()
    source=work/'quake.spr';palette=work/'palette.lmp'
    source.write_bytes(struct.pack('<4sii fiiifi'.replace(' ',''),b'IDSP',1,2,2.0,2,1,1,0.0,0)+struct.pack('<iiiii',0,-1,1,2,1)+bytes([7,255]))
    palette.write_bytes(bytes(i//3 for i in range(768)))
    quake_hash=hashlib.sha256(source.read_bytes()).hexdigest()
    run('convert-quake',source,'--palette',palette,'--output',work/'goldsrc.spr')
    assert json.loads(run('info',work/'goldsrc.spr','--json').stdout)['version']==2
    run('convert-quake',source,'--palette',palette,'--output',source,expected=1)
    assert hashlib.sha256(source.read_bytes()).hexdigest()==quake_hash
    run('formats')
    for name,digest in before.items():assert hashlib.sha256((inputs/(name+'.spr')).read_bytes()).hexdigest()==digest

destination=artifacts/'phase03-validation';destination.mkdir(exist_ok=True)
report={'Checks':checks,'Published':options.published,'FourModeSheetMetadataRoundTrip':True,'BatchMatchesIndividualPng':True,
        'ExistingOutputsProtected':True,'QuakeConvertedToNewV2':True,'SyntheticSourcesUnchanged':True}
(destination/('published-cli.json' if options.published else 'cli.json')).write_text(json.dumps(report,indent=2),encoding='utf-8')
print(f'PASS: {checks} Phase 3 CLI checks; synthetic sources unchanged; no runtime paths recorded.')
