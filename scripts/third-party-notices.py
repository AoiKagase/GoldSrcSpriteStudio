"""List exact runtime packages and retain package license notices for local folder distribution."""
from pathlib import Path
import json,xml.etree.ElementTree as ET,shutil
root=Path(__file__).resolve().parent.parent
packages={}
for lock in (root/'src').glob('*/packages.lock.json'):
    for framework,deps in json.loads(lock.read_text(encoding='utf-8')).get('dependencies',{}).items():
        for name,details in deps.items():
            if details['type']!='Project': packages[name]=details['resolved']
destination=root/'artifacts/third-party'; destination.mkdir(parents=True,exist_ok=True)
lines=['# 第三者依存パッケージ\n', '生成元: 各src projectのpackages.lock.jsonとNuGet nuspec。テスト専用依存は除外。\n',
       '本アプリ自体のライセンスは未決定。以下は各依存のライセンスであり、アプリのライセンス宣言ではない。\n',
       'SkiaSharpのnative componentと.NET self-contained配布物のnoticeも同梱時に保持する。パッケージ内のlicense/noticeファイルはartifacts/third-partyへ抽出する。\n',
       '| Package | Version | License |\n|---|---|---|']
for name,version in sorted(packages.items(),key=lambda x:x[0].lower()):
    package=root/'.packages'/name.lower()/version
    nuspec=next(package.glob('*.nuspec'))
    document=ET.parse(nuspec).getroot()
    ns={'n':document.tag.split('}')[0].strip('{')} if '}' in document.tag else {}
    metadata=document.find('n:metadata' if ns else 'metadata',ns)
    license=metadata.find('n:license' if ns else 'license',ns)
    text=license.text if license is not None else 'See package notices'
    lines.append(f'| [{name}](https://www.nuget.org/packages/{name}/{version}) | {version} | {text} |')
    for source in package.rglob('*'):
        if source.is_file() and any(k in source.name.lower() for k in ['license','notice','copyright']) and source.suffix.lower() not in ['.dll','.pdb']:
            target=destination/name/version/source.relative_to(package)
            target.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(source,target)
(root/'docs/THIRD_PARTY_NOTICES.md').write_text('\n'.join(lines)+'\n',encoding='utf-8')
print(f'Listed {len(packages)} exact runtime packages; retained license notices in artifacts/third-party.')
