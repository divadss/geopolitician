# Plán optimalizace přenosů mezi backendem a frontendem

**World 2000 · 19. 12. 2026 · výchozí verze `cc64f8c` · cílový server se dvěma CPU jádry**

## Výsledek implementace

V kombinovaném scénáři klesl součet komprimovaných těl odpovědí ze 4,91 MB na 1,14 MB. Otevření jídla z detailu Česka vyžadovalo 2,0 kB, měsíční aktualizace 142,6 kB a pět denních změn přiblížené mapy 33,8 kB. Všechny tři cíle vyšly ve všech třech průchodech. Srovnávací běhy používají novější základ `b5df211`.

Šest změn zahrnuje místní výběr tras jídla, uchování výchozích pohledů při střídání vrstev, přenos přesunutých vojenských značek odkazem, srovnání jedné země, podmíněné načítání profilů a místní výběr dopravy. [Výsledky a reprodukce měření](PERFORMANCE.md#world-2000-network-traffic) popisují i hranice měření. Následuje původní plán s označením ověřených úkolů. Další rozšíření SignalR na skupiny detailních pohledů zůstává podmíněné samostatným měřením.

## Výchozí měření a cíle

Velikosti v tabulce uvádějí komprimovaná těla zpráv v desetinných kB. Při porovnání jsme původní i navržený JSON znovu zabalili pomocí Brotli na úrovni 1. Cíle platí pro uvedené scénáře.

| Scénář | Původní přenos | Experiment | Cíl pro nasazení |
|---|---:|---:|---:|
| Otevření panelu jídla z detailu Česka 1. 2. 2000 | 825,7 kB | 2,0 kB | do 5 kB |
| Aktualizace českého pohledu s otevřeným panelem jídla z 6. 2. na 1. 3. 2000 | 969,2 kB | 134,5 kB | do 150 kB |
| Přiblížená mapa, součet pěti denních aktualizací od 2. do 6. 2. 2000 | 131,2 kB | 32,3 kB | do 40 kB |

Samostatné měření v Edge při rozlišení 1 366 × 768 ukázalo přibližně 773 kB při otevření panelu jídla, 118 kB pro první stažení žebříčků a 2,6 kB za jeden požadavek na český profil. Prohlížeč vyjednává kompresi se serverem. Tyto hodnoty proto porovnáváme jen s opakováním stejného testu v prohlížeči.

## Pořadí práce

### 0. Zajistit opakovatelné měření

- [ ] Doplnit měření do [výkonnostních testů webu](../web/tests/zz-performance.spec.mjs). Použít dočasnou databázi z [testovacího serveru](../web/tests/start-server.mjs), sestavení Release a čistý profil prohlížeče.
- [x] Omezit server na dva logické procesory pomocí afinity nebo dvou vCPU a nastavit `DOTNET_PROCESSOR_COUNT=2`. Obě verze měřit na stejných procesorech bez souběžné testovací sady.
- [x] Z 1. 1. 2000 provést příkaz `month`, pět příkazů `step` a další `month`. Zvlášť zaznamenat první načtení, běžné dny, měsíční uzávěrku a návrat na už otevřený detail ČR → Německo → ČR bez posunu data.
- [ ] Měřit počet požadavků, přenesené bajty HTTP a SignalR, počty úplných odpovědí, rozdílů a odpovědí 304. Vedle objemu dat sledovat čas CPU serveru, paměť, čas simulačního kroku a 95. percentil odezvy klienta. Pro každý scénář provést alespoň tři běhy a uvést rozptyl výsledků.

### 1. Posílat jen trasy jídla související s výběrem

Český panel využil 84 z 33 043 tras, Praha jen čtyři. Dnes [Worlds.cs](../src/WorldSim.Server/Worlds.cs) vrací všechny trasy a [FoodPanel.vue](../web/src/FoodPanel.vue) je následně filtruje.

- [x] Přesunout výběr na server. Pro stát zahrnout všechny jeho regiony podle zobrazeného stavu světa, pro region jen jeho vlastní ID. Zachovat trasu, pokud do výběru patří alespoň jeden konec. Vnitrostátní trasu vrátit právě jednou a zachovat pořadí, cenu i jednotku jídla.
- [ ] Při prvním požadavku na danou revizi vytvořit sdílený index tras podle koncových regionů. Ověřit, jestli na dvou jádrech vychází lépe než jednoduchý průchod seznamem. Výsledek výběru nesmí přepsat sdílená data ostatních hráčů.
- [x] Zavést volitelný režim pro nový klient v [App.vue](../web/src/App.vue) a zahrnout jej do klíče pohledu v [LiveViews.cs](../src/WorldSim.Server/LiveViews.cs). Zachovat globální odpověď pro starší klienty a požadavky bez výběru.
- [ ] Ověřit shodu s původním filtrem pro Česko, Prahu, velký stát, území bez tras a archivní pohled. Porovnat také dovoz, vývoz, domácí přesuny a nedostatky. Při přepínání zemí změřit i součet přenosů, protože globální seznam dosud mohl zůstat v klientovi.

### 2. Nepřenášet znovu vojenské značky posunuté v seznamu

Dne 3. 2. 2000 poslal server na přiblíženou mapu 815 řádků. Jen 18 z nich nebylo možné převzít z předchozího seznamu. Změnu indexu dnes server chápe jako změnu obsahu.

- [x] V [LiveViews.cs](../src/WorldSim.Server/LiveViews.cs) doplnit alternativní zápis změn. Souvislé úseky shodných značek odkázat na jejich pozici a délku v předchozí odpovědi. Nové nebo změněné značky přenést celé. Při shodě otisku ověřit také obsah.
- [x] V [live-view.ts](../web/src/live-view.ts) složit nový seznam v přesném pořadí včetně duplicit. Před použitím ověřit token výchozího pohledu, hranice úseků a výslednou délku. Při chybě načíst plný pohled.
- [x] Formát posílat jen klientům, kteří jej podporují. Začít přiblíženou mapou přes HTTP. Zachovat současný zápis pro malé změny, kde může být kratší. Na dvou jádrech se vyhnout dvojí kompresi při každém požadavku.
- [x] Po každém kroku porovnat celý složený seznam s plnou odpovědí. Otestovat vložení, odebrání, přeskupení, změnu počtu osob, přiblížení mapy, přepnutí země i ztrátu výchozího pohledu.

### 3. Omezit opakované stahování profilů a žebříčků

- [x] Pro `/profile` přidat podmíněné načítání přes `ETag` a `If-None-Match`. U českého profilu bylo šest odpovědí od 1. do 6. února obsahově shodných. Cílem je jedno tělo odpovědi a pět potvrzení 304. Každé potvrzení stále přenáší hlavičky.
- [ ] V [HistoricalViews.cs](../src/WorldSim.Server/HistoricalViews.cs) zohlednit i změny během měsíce, například účinnost členství nebo změnu správy. Klient musí oddělit scénář, větev, území a živý či archivní pohled. Ověřit, že při skutečné změně obdrží nový obsah.
- [x] V [atlas.ts](../web/src/observer/atlas.ts) zjistit, které údaje z `/rankings` využívá první detail země. Pokud stačí menší souhrn, načíst úplné pořadí až při otevření funkce, která ho potřebuje. Ověřit shodu pořadí, ukazatelů a data vydání.

### 4. Prověřit dopravu a výpadky mezipaměti

Při střídání pěti pohledů se u dopravy místo běžné změny kolem 5 kB objevila úplná odpověď o velikosti 483 kB. Příčinu je potřeba potvrdit měřením.

- [ ] V [LiveViews.cs](../src/WorldSim.Server/LiveViews.cs) rozlišit chybějící výchozí pohled, neslučitelný rozsah a situaci, kdy je plná odpověď menší. Změřit četnost při dnešním limitu 96 MiB a při více pozorovatelích.
- [x] Oddělit data potřebná pro detail terminálu od celosvětové vrstvy dopravy. Zachovat všechny pohyby potřebné pro vykreslení zapnuté mapové vrstvy. Ověřit i detail letiště, přístavu a námořní přepravy.
- [x] Porovnat počet úplných stažení a spotřebu paměti před změnou a po ní. O navýšení limitu rozhodnout až podle výsledků na cílovém serveru.

### 5. Rozšířit sdílené aktualizace jen pro často používané pohledy

- [ ] Pomocí [benchmarku pozorovatelů](../web/tests/bench-observers.mjs) porovnat HTTP a SignalR pro 50, 100 a 500 klientů. Změřit společnou mapu, stejný detail země a různé země současně.
- [ ] Pokud se pohledy často opakují, vyzkoušet sdílenou aktualizaci podle scénáře, větve, výběru, vrstev, metriky a verze formátu. Vycházet z [SharedOverviews.cs](../src/WorldSim.Server/SharedOverviews.cs). Sdílet jen veřejné potvrzené údaje. Po odpojení posledního pozorovatele výpočet zastavit.
- [ ] Zachovat podmíněné HTTP pro archiv, úsporný režim a obnovu po výpadku. Rozšíření nasadit pouze při prokazatelné úspoře CPU nebo přenosů bez zhoršení odezvy a rychlosti simulace.

## Podmínky nasazení

Každou změnu vyhodnotit samostatně proti stejné výchozí verzi. Výsledky zapsat do [PERFORMANCE.md](PERFORMANCE.md) včetně verze kódu, zátěže, komprese a počtu klientů.

1. Hráč po sloučení změn uvidí stejné hodnoty, pořadí a potvrzené události k datu pohledu jako při úplném načtení. Ověřit živou hru, archiv, změnu větve a návrat po odpojení.
2. První dvě úpravy splní cíle z tabulky. U dalších doložit skutečnou úsporu oproti výchozímu měření. Pokud se na dvou jádrech opakovaně zhorší 95. percentil odezvy nebo čas simulace, před nasazením zjistit příčinu.
3. Nejprve nasadit server podporující původní i nový formát, potom zapnout nový režim ve frontendu. Při potížích klient přestane žádat nový formát, zahodí nekompatibilní lokální pohled a stáhne úplný stav.
