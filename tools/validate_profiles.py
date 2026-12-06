import json,glob,sys
bad=0
for f in glob.glob('src/ModKit/profiles/*.json')+glob.glob('src/ModKit/profiles/games/*.json'):
    if 'catalog-' in f: continue
    d=json.load(open(f,encoding='utf-8'))
    m=d.get('modding')
    if not m: continue
    src=set(m.get('sources',{}))
    def chk(x,path):
        global bad
        if isinstance(x,dict):
            for s in x.get('src',[]):
                if s not in src: print(f,path,'bilinmeyen kaynak',s); bad+=1
            for k,v in x.items(): chk(v,path+'/'+k)
        elif isinstance(x,list):
            for i,v in enumerate(x): chk(v,path+f'[{i}]')
    chk(m,'modding')
    for L in m.get('loaders',[]):
        if not L.get('src'): print(f,L['id'],'loader kaynaksiz'); bad+=1
    for T in m.get('modTypes',[]):
        if not T.get('src'): print(f,T['id'],'modType kaynaksiz'); bad+=1
    if 'unverified' not in m: print(f,'unverified yok'); bad+=1
    print('ok' if not bad else 'HATA',f)
sys.exit(1 if bad else 0)
