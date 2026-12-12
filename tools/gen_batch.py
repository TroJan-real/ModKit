import json,os,re,sys
START=int(sys.argv[1]);END=int(sys.argv[2])
cat=json.load(open('src/ModKit/profiles/catalog-games.json',encoding='utf-8'))
out='src/ModKit/profiles/games';os.makedirs(out,exist_ok=True)
DATE="2026-12-06"
UE_SRC={
 "ue-pak-guide":"https://steamcommunity.com/sharedfiles/filedetails?id=3722800351",
 "ue-oblivion-nexus":"https://www.nexusmods.com/oblivionremastered/mods/4639",
 "ue-mr-manager":"https://github.com/Stwinklein/MarvelRivalsModManager",
 "ue-codevein-tool":"https://github.com/AmionSky/cvmodtool"}
BEP_SRC={
 "bep-pack":"https://thunderstore.io/c/lethal-company/p/BepInEx/BepInExPack/",
 "bep-valheim":"https://thunderstore.io/c/valheim/p/denikson/BepInExPack_Valheim/",
 "bep-gh":"https://github.com/BepInEx/BepInEx/releases",
 "bep-vmm":"https://docs.rs/crate/valheim-mod-manager/0.3.0"}
def slug(n): return re.sub(r'[^a-z0-9]+','-',n.lower()).strip('-')
def ue(g):
    return {"schema":2,"verifiedLevel":"family","verifiedOn":DATE,"family":"unreal-pak","sources":UE_SRC,
     "loaders":[{"id":"ue4ss","name":"UE4SS","required":False,"requiredFor":"Lua/Blueprint script modları (.pak modları için gerekmez)","src":["ue-pak-guide","ue-oblivion-nexus"],
       "download":{"type":"github","repo":"UE4SS-RE/RE-UE4SS","autoInstallable":True},
       "install":{"method":"extract","dest":"<ProjeKlasörü>/Binaries/Win64","note":"ue4ss klasörü ve dwmapi.dll, oyunun *-Shipping.exe dosyasının yanına gelir."},
       "detect":["dwmapi.dll","ue4ss"]}],
     "paths":{"modsFolder":"<ProjeKlasörü>/Content/Paks/~mods","createIfMissing":True,
       "projectDirNote":"<ProjeKlasörü>: içinde Content/Paks bulunan oyun klasörü (oyuna göre adı değişir)."},
     "modTypes":[{"id":"pak-mod","name":"Pak modu (.pak/.utoc/.ucas)","src":["ue-pak-guide","ue-mr-manager"],
       "detect":{"anyExt":[".pak",".utoc",".ucas"]},
       "install":{"method":"copyFlat","dest":"<ProjeKlasörü>/Content/Paks/~mods",
         "rules":["Dosyalar klasörsüz, doğrudan ~mods içine konur (indirilen klasörün kendisi değil).","~ işareti zorunlu; 'mods' adlı klasör oyun tarafından yok sayılır.","Aynı ada sahip .pak/.utoc/.ucas dosyaları tek mod sayılır."]},
       "remove":{"method":"deleteByStem","target":"<ProjeKlasörü>/Content/Paks/~mods","note":"Aynı ada sahip .pak/.utoc/.ucas dosyalarının hepsi silinir."}},
       {"id":"ue4ss-script","name":"UE4SS script modu","src":["ue-pak-guide"],"requiresLoader":"ue4ss",
        "install":{"method":"extract","dest":"ue4ss/Mods"}}],
     "unverified":["Bu oyunun gerçekten ~mods klasörünü kullandığı (katalogdan geliyor, oyuna özel kaynakla doğrulanmadı)",
       "<ProjeKlasörü> adı ve oyun exe'si","Dosya adı eki (_P) gerekli mi (Code Vein aracında önemli; bu oyun için bilinmiyor)",
       "Modu silmeden devre dışı bırakma (Marvel Rivals aracı ~mods dışına taşıyor; bu oyun için doğrulanmadı)",
       "Bu oyunda UE4SS'in çalışıp çalışmadığı"]}
def bep(g):
    return {"schema":2,"verifiedLevel":"family","verifiedOn":DATE,"family":"bepinex","sources":BEP_SRC,
     "loaders":[{"id":"bepinex","name":"BepInEx","required":True,"src":["bep-pack","bep-gh"],
       "download":{"type":"github","repo":"BepInEx/BepInEx","autoInstallable":True,
         "note":"Unity Mono: BepInEx 5 (v5.4.x). IL2CPP: BepInEx 6 / Bleeding Edge sürümleri (GitHub sürüm notları). Oyuna özel hazır paket varsa (ör. Valheim) o kullanılmalı."},
       "install":{"method":"extract","dest":"gameRoot","detail":"Zip içeriği oyun exe'sinin bulunduğu klasöre taşınır; winhttp.dll ve doorstop_config.ini de oyun klasörüne gelir."},
       "afterInstall":"Oyunu bir kez çalıştır; BepInEx konsolu açılır ve klasörleri oluşturur.",
       "detect":["BepInEx","winhttp.dll","doorstop_config.ini"]}],
     "paths":{"modsFolder":"BepInEx/plugins","configFolder":"BepInEx/config"},
     "modTypes":[{"id":"bepinex-plugin","name":"BepInEx eklentisi (.dll)","src":["bep-pack","bep-vmm"],
       "install":{"method":"extract","dest":"BepInEx/plugins","note":"Mod dll'leri BepInEx/plugins içine; bazı modlar kendi klasörüyle (<Sahip-ModAdı>) gelir."},
       "remove":{"method":"deleteModFiles","target":"BepInEx/plugins/<mod>","keep":["BepInEx/config"]}}],
     "unverified":["Bu oyunun Mono mu IL2CPP mi olduğu (BepInEx sürümü buna göre seçilir)","32-bit / 64-bit","Bu oyun için hazır özel BepInEx paketi var mı",
       "Bu oyunda BepInEx modlarının çalıştığı (katalogdan geliyor, oyuna özel kaynakla doğrulanmadı)","Mod başına bağımlılıklar"]}
def skel(g):
    return {"schema":2,"verifiedLevel":"catalog","verifiedOn":DATE,"sources":{},"loaders":[],"modTypes":[],
     "unverified":["Bu oyun için kaynaklı araştırma henüz yapılmadı.","modFolder ve rules alanları katalogdan geldi, doğrulanmadı.","Gerekli mod altyapısı (loader) bilinmiyor."]}
cnt={}
for g in cat[START:END]:
    mf=g['modFolder']
    if mf=='BepInEx/plugins': m=bep(g);t='family-bepinex'
    elif '~mods' in mf: m=ue(g);t='family-unreal-pak'
    else: m=skel(g);t='catalog'
    cnt[t]=cnt.get(t,0)+1
    fp=f"{out}/{slug(g['name'])}.json"
    if os.path.exists(fp):   # elle duzeltilmis profili (kural/kaynak eklenmis) ezme
        old=json.load(open(fp,encoding='utf-8'));om=old.get('modding',{})
        if old.get('rules') or om.get('sources') or om.get('loaders'):
            if om.get('verifiedLevel')=='catalog' and old.get('rules'): print('KORUNDU',fp); continue
    d={k:g[k] for k in ('name','exe','files','modFolder','rules','steamAppId') if k in g}
    d['modding']=m
    json.dump(d,open(f"{out}/{slug(g['name'])}.json",'w',encoding='utf-8'),ensure_ascii=False,indent=2)
print(cnt)
