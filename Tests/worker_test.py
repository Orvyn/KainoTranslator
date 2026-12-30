from pathlib import Path
import tempfile, os, sys, json, subprocess
worker=Path(__file__).resolve().parents[1]/'ScreenTranslator'/'Python'/'easyocr_worker.py'
with tempfile.TemporaryDirectory() as d:
    Path(d,'easyocr.py').write_text('''class Reader:
 def __init__(self,*args,**kwargs):pass
 def readtext(self,path,**kwargs):
  if path=="error":raise RuntimeError("test error")
  return [path]
''',encoding='utf-8')
    data='японский 日本語.png\nerror\nB\nEXIT\n'.encode('utf-8-sig')
    proc=subprocess.run([sys.executable,str(worker),'--lang','ja'],input=data,capture_output=True,timeout=10,check=True,
        env={**os.environ,'PYTHONPATH':d,'PYTHONIOENCODING':'cp1251'})
    out=proc.stdout.decode('utf-8').splitlines()
    assert out[0]=='READY'
    assert json.loads(out[1])['lines']==['японский 日本語.png']
    assert json.loads(out[2])['error']=='test error'
    assert json.loads(out[3])['lines']==['B']
    print('PASS worker protocol')
