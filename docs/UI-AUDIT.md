# Audit hráčského rozhraní Geopolitician

14. prosince 2026 · World 2000 · české rozhraní

## Stav po úpravách

| Oblast | Změna v rozhraní |
| --- | --- |
| Mapa | Předvolby a přepínače jsou společně ve Vrstvách mapy. U aktivních občanských událostí se rozlišuje stav na světě a ve výřezu. Volba Skrýt vrstvy vypíná překryvy a ponechává podklad a ukazatel. Nastavení se ukládá podle scénáře. |
| Vyhledávání | Rejstřík kombinuje původní názvy s českými jmény a rozlišuje druh místa. Pro nepřeložené místní názvy zůstává původní zápis. Dostupnost ukazatelů se řídí pravidly scénáře. |
| Území | Pět hlavních sekcí má stejné pořadí na telefonu i počítači. Území a obyvatelstvo je v Přehledu, veřejné finance a daně v Ekonomice, terminály v Dopravě. Při změně země zůstává otevřená dostupná sekce. Sbalení detailu na telefonu ponechá výběr i místo v obsahu. |
| Hodnoty | [Rozpočtové součty](../web/src/budget.ts) zahrnují investice, úroky a oba evropské toky. Přehled a žebříčky používají nominální HDP na obyvatele. U reálné mapové veličiny je vyznačen cenový základ. Výsledky vycházejí z údajů k datu pohledu. |
| Podrobnosti | Do jednotlivých částí Ekonomiky vedou odkazy. V Politice mají v regionu přednost místní údaje. Veřejná bezpečnost má vlastní období pro roční souhrn. Potraviny oddělují vnitrostátní přepravu od dovozu a vývozu. EU zůstává u příslušných zemí v Diplomacii a rozpočtu. |
| Události a srovnání | Události sdružují rychlé zprávy a filtry. Odtud lze přejít na vydání novin. Deník dál nabízí kroniku a srovnávání. Trvalé sledování na zařízení lze využít při výběru zemí pro srovnání. |
| Vzhled a účet | Světlé a tmavé plochy používají společné proměnné. [Formátování](../web/src/format.ts) reaguje na jazyk. Účet nabízí historii útrat i oprávněnou správu. Při pauze lze číst historii zásahů. |

### Politický atlas a čtení údajů

- **Vrstvy mapy → Předvolba mapy → Politický atlas** zapne sídla, zeměpisnou síť, řeky a jezera. Skryje značky armád i dopravy. Přepínače se ukládají pro každý scénář zvlášť. Dvojitý kroužek označuje [sídla vlád ve výchozím roce](../web/src/capital-places.ts), která obsahuje vrstva sídel. Značka nesleduje pozdější přesun vlády.
- **Přehled** umožňuje přepnout mezi stručným a podrobným výpisem. V části **Vývoj a světové pořadí** se změny vztahují k předchozímu měsíci a ke stejnému měsíci minulého roku. Chybí-li srovnatelná kladná základna, procentní změna se nezobrazí.
- **Ekonomika** uvádí hlavní částky ve zkráceném tvaru. Volba **Podrobné částky a přepočet na USD** vrátí číselný rozpis a pro jiné měny dolarový ekvivalent. **Žebříčky** mají jednotky v záhlaví. Kontinent, organizace a režim se vybírají přes **Další filtry**.
- Na počítači lze mezi uloženými stavy přecházet také posuvníkem. Na telefonu zůstává výběr data ve spodní liště. Prohlížení historie nemění hodiny světa. Pozastavit simulaci smí jen správce.
- Nový návštěvník začíná ve světlém motivu. Uložený tmavý motiv má přednost. Na telefonu se panel země otevře jen přes část mapy. Tažením za horní okraj lze panel zvětšit nebo zmenšit.

### Opakovatelná kontrola

[Regresní testy rozhraní](../web/tests/ui-audit.spec.mjs) spouštějí v oddělené testovací databázi mobilní průchod Prahou a kontrolu českého rozpočtu po uzávěrce. V adresáři `web` je po sestavení serveru a webu lze spustit příkazem `npx playwright test ui-audit.spec.mjs`. Pokrývají také různé kombinace příspěvků a grantů a navigaci podle dostupnosti sekcí. Širší průchody jsou v testech [atlasu](../web/tests/atlas-tools.spec.mjs), [pozorovatele](../web/tests/observer.spec.mjs) a [hráče](../web/tests/player.spec.mjs).

## Původní nálezy před úpravami

Následující měření a ukázky zachycují výchozí podobu rozhraní. Částky patří ke konkrétnímu běhu simulace a po změnách kalibrace se mohou lišit.

**Nejdřív bych opravil čitelnost a důvěryhodnost čísel.** Potom bych sjednotil ovládání mapy a zkrátil cestu od konkrétní události k jejímu vysvětlení. Hra má podrobné údaje i užitečné zkratky. Nejvíc času hráči zabere poznat, co už dané číslo zahrnuje, za jaké území platí a kde příště najde stejný pohled.

## Původní pořadí oprav

| Priorita | Problém a postup ověření | Jak poznat opravu |
| --- | --- | --- |
| 1 | **Světlý motiv.** Otevřít Česko a Ekonomiku. Tmavý text názvu státu, data, nadpisu a HDP téměř splývá s tmavým pozadím. Na světlé kartě jsou některé ukazatele naopak velmi světlé. Problém v hlavičce se projevuje při 390 × 844 i 1 280 × 720. | V obou motivech přečtu název, datum, štítky a hodnoty včetně rozbalených a neaktivních stavů. |
| 1 | **Rozpočet.** Po uzávěrce porovnat Přehled → Rozpočet, odvětví a dodavatelé, Ekonomiku a Daně. Zkrácený rozpis vynechává obě evropské položky. | Rozdíl celkových příjmů a výdajů souhlasí se saldem za stejný měsíc před zaokrouhlením. |
| 1 | **HDP na obyvatele.** Přehled a světové pořadí používají pod stejným názvem různé cenové základy. | Kliknutí na hodnotu otevře pořadí téhož ukazatele. Reálné a nominální hodnoty mají odlišný popisek. |
| 1 | **Značky přes nabídku.** Na telefonu otevřít Vrstvy mapy při pohybu na mapě. Značky přesunů překrývají nabídku. | Při posunu i animaci zůstávají značky pod rozbalenou nabídkou. Celá plocha nabídky reaguje pouze na její ovládání. |
| 1 | **Hledání v češtině.** V Ctrl+K hledat „Praha“. Žádný výsledek. „Prague“ ve stejném okně vrátí region, město, letiště a nádraží. | Obě jména najdou stejné místo. Výsledky jasně odliší město, region a jednotlivé uzly. |
| 2 | **Vrstvy bez viditelné odezvy a nesouhlasící přepínače.** Zapnout Občanský život na začátku scénáře, vyzkoušet Skrýt vrstvy a jednotlivé podtypy. | U každé zapnuté vrstvy je zřejmý výsledek nebo konkrétní důvod, proč nic nevidím. |
| 2 | **Rozsah a období.** Zvolit Prahu a otevřít Politiku, Daně a Bezpečnost. Porovnat údaje před a po první uzávěrce. | Každý blok označuje skutečné území a období. Dosud neuzavřené výsledky nelze zaměnit za potvrzenou nulu. |
| 2 | **Navigace a duplicity.** Otevřít žebříčky třemi cestami, vystřídat zemi a na telefonu přejít gestem dál z Ekonomiky. | Jeden význam každé akce, stejné pořadí dotykem i tlačítkem, zachovaný ukazatel, filtr a návrat. |
| 2 | **Čeština.** Ve stejné sekci se střídají jazyky, oddělovače tisíců, desetinná znaménka i zápisy měsíců. | Jednotný zápis čísel, dat, měn, jednotek a popisků včetně nápovědy a přístupných názvů. |
| 3 | **Dlouhé sestavy, prázdné oddíly a účty.** Ekonomika má po měsíci 24 nadpisů a rozbalovacích řádků. Zemi bez námořnictva se opakovaně ukazují jeho nuly. | První obrazovka vysvětlí hlavní změny, detail je dostupný po rozbalení a nerelevantní sekce nepřekážejí. |

Priorita 1 znamená nečitelnost, zablokovanou cestu k cíli nebo riziko nesprávného závěru z čísel. Priorita 2 znamená opakované bloudění nebo nejasný rozsah. Priorita 3 zjednodušuje čtení a obsluhu.

## Tři případy, kde záleží na definici čísla

### Rozpočet po lednu 2000

V testu Česka k 1. únoru jsou v [měsíčním rozpočtu](../web/src/EconomicPanel.vue) běžné příjmy 45 448,34 mil. Kč a přijaté prostředky EU 279,30 mil. Kč. Výdaje včetně úroků činí 50 172,36 mil. Kč. [Rychlý přehled](../web/src/observer/CountryPulse.vue) pracuje jen s běžnými příjmy a v případě plátce by vynechal také příspěvek do EU.

| Přepočet v milionech Kč | Příjmy | Výdaje | Rozdíl |
| --- | ---: | ---: | ---: |
| Ze složek použitých v rychlém přehledu | 45 448,34 | 50 172,36 | −4 724,02 |
| Se všemi platbami podle účtu simulace | 45 727,64 | 50 172,36 | −4 444,72 |

První rozdíl jsem dopočítal ze složek. Samotný rychlý přehled zobrazuje dva pruhy v měně přehledu. Druhý rozdíl odpovídá saldu v Daních. Doporučuji používat jediný [rozpočtový rozklad](../src/WorldSim.Core/EconomicAccounts.cs) pro všechna tři místa. U členů a příjemců ukázat jednotlivé platby po rozbalení. Stav vztahu k EU patří dál do Diplomacie. **Samostatnou kartu ani mapovou vrstvu EU bych nepřidával.**

### HDP na obyvatele

[Přehled](../web/src/TerritoryOverview.vue) používá reálnou produkci ve výchozích cenách. [Vývoj a světové pořadí](../web/src/observer/CountryPulse.vue) a [žebříček](../src/WorldSim.Server/RankingViews.cs) berou nominální produkci. Oba výpočty převádějí jeden měsíc na roční tempo. Skutečný součet dvanácti uzavřených měsíců má v [číselníku](../web/src/rankings.ts) vlastní položku.

V přehledu Česka jsem viděl „$5,998.7“ a ve stejném panelu po rozbalení světového pořadí „6,01 tis. USD“. Při lednové produkci 5 125,83 mil. výchozích USD a 5 131,43 mil. běžných USD a stejných 10 253 924 obyvatelích vychází po přepočtu **5 998,7** a **6 005,2 USD na obyvatele**. Oba výsledky mají smysl. Jednu definici bych použil ve výchozím srovnání i na mapě. U druhé bych v názvu výslovně uvedl cenový základ. Vedle údaje má být snadno dostupné období, cenový základ, použitá měna a informace „měsíční hodnota × 12“.

### Kriminalita a platnost souhrnů

V [Bezpečnosti](../web/src/PublicSafetyPanel.vue) mění výběr měsíce tabulku i její datum. Míra na 100 000 obyvatel za dvanáct měsíců se dál čte ze [souhrnu k datu pohledu](../src/WorldSim.Server/SafetyViews.cs). To je vidět v kódu a projeví se až s delší historií. U souhrnu zobrazit vlastní interval, případně ho přepočíst z dostupných měsíců končících zvoleným měsícem. Pokud není kompletní řada, vysvětlit, kolik období chybí. Do hráčského pohledu patří pouze potvrzené údaje dostupné k vybranému datu.

## Mapa a ovládání světa

| Prvek | Kde se hráč ztratí | Doporučená změna |
| --- | --- | --- |
| **Občanský život** | V úvodním stavu World 2000 jsem přepínač zapnul a na mapě zůstalo 0 značek. Server vybírá nejnovější nevyřešený případ s časovou osou v každém regionu. Archiv vyřešených případů je v Bezpečnosti. | Přejmenovat na **Aktivní občanské události**. Uvést počet zasažených regionů. Odlišit prázdný svět, prázdný výřez mapy a načítání. Přidat odkaz na historii vybrané země. |
| **Vše / Skrýt vrstvy** | Přepínače ponechají beze změny občanský život, mořské oblasti a územní správu. Uživatel může po skrytí stále vidět značky. | Rozdělit seznam na podklad, ukazatel a překryvy. Všem překryvům přiřadit společné zapnutí a vypnutí. Zachovat podklad i zvolený ukazatel. |
| **Obchod** | Pod tímto názvem se aktivují civilní terminály a infrastruktura. Zároveň se ruší výběr energetických toků a vypnou se osobní spoje. Předvolba sama nevybírá žádný tok zboží. | Současnou volbu nazvat **Dopravní uzly**. Označení Obchod použít u skutečných toků s jednotkou, obdobím a směrem. |
| **Režimy mapy a Vrstvy mapy** | Ikona vrstev vlevo vede k předvolbám. Horní tlačítko vede do jiného seznamu. Obě místa nabízejí i Obchod a příbuzné volby pro armádu. | Jedno místo pro nastavení mapy. Předvolby nahoře, pod nimi viditelné dílčí změny. Tlačítko Politická mění podklad, předvolba Politická mapa navíc mění úroveň a překryvy. Rozlišit názvy. |
| **Reliéf, klima a pokryv** | Volba klimatických pásem přepne i smíšený podklad na fyzický. Zobrazení ukazatele ze žebříčku umí nastavit politickou mapu a ponechat fyzickou vrstvu i její legendu. | Vést změny přes jednu společnou funkci. Při změně ukazatele ponechat podklad. Při výběru fyzické vrstvy nabídnout smíšený pohled. Sjednotit stav nabídky s legendou. |
| **Vlajky a značky** | Vypnuté Vlajky a zapnutá Armáda stále ukazují mnoho vlajek s číslem. Uživatel musí odhalit, že přepínač spravuje jiný typ značky. | Pojmenovat **Vlajky u názvů** a **Souhrny armád**. Do legendy přidat vzor značky s vysvětlením jednotky. |
| **Přiblížení a viditelnost** | Regionální základny, přístavy a letiště mají hranici přiblížení 4. Regionální pohled v automatickém režimu začíná na 4,5. Přepínač Regionální základny navíc zapíná i podtypy, jejichž vlastní políčka mohou zůstat prázdná. | Uvádět „Zobrazí se po přiblížení“ a nabídnout přiblížení. Nadřazená volba má ukazovat částečný výběr. Vypnutí podtypu musí být vidět na mapě. |
| **Ukazatel, barvy a legenda** | Běžné ukazatele mají pevné intervaly. Ukazatel ze žebříčku používá kvantily aktuálních zemí. Stejná barva tak může po posunu času vyjadřovat jinou hodnotu. Na přepínači regionů chybí informace, že některá data jsou jen za stát. | Odlišit „pevná stupnice“ a „relativní pořadí“. V legendě uvést jednotku, období, územní úroveň a počet zemí s údajem. Umožnit zamknout stupnici při srovnání v čase. |
| **Hledání ukazatelů** | Horní seznam vypíná ukazatele podle schopností scénáře. [Vyhledávání](../web/src/observer/AtlasFinder.vue) vkládá do výsledků všechny běžné ukazatele. [Volba výsledku](../web/src/App.vue) je nastaví bez stejné kontroly. | Použít [stejná pravidla dostupnosti](../web/src/App.vue) pro seznam, vyhledávání a předvolby. U nepodporované volby sdělit důvod. |
| **Výchozí pohled a soustředění** | Návrat na celý svět zavře výběr. Režim soustředění rovněž zavírá panely a skryje datum. Po návratu se nepokračuje v původním detailu. | Oddělit změnu kamery od zrušení výběru. Při návratu ze soustředění obnovit zemi, sekci a pozici. Zachovat malé označení archivu. |
| **Zapamatování nastavení** | Ukládají se například vlajky, armáda a terminály. Občanský život, mořské oblasti a sídla se po načtení vracejí k výchozím hodnotám. | Zavést jednu sadu předvoleb zobrazení pro každý scénář. Ukázat, co je uloženo na zařízení, a nabídnout obnovu výchozích voleb. |

Podklady v kódu jsou v [App.vue](../web/src/App.vue), [přepínání vrstev](../web/src/App.vue), [vykreslení mapy](../web/src/MapCanvas.vue), [mapových značkách](../web/src/MapCanvas.vue), [výběru občanských událostí](../src/WorldSim.Server/Worlds.cs) a [výpočtu legend](../web/src/observer/atlas.ts).

## Co má mít společný vstup

| Dnešní místa | Co hráč skutečně potřebuje | Návrh |
| --- | --- | --- |
| Spodní **Zprávy**, levé **Zpravodajství**, noviny v **Deníku**, pohyblivý titulek a poslední zprávy země | Rychle zjistit, co se stalo, kde a proč. Současné zprávy mají vyhledávání a filtry podle země, regionu a typu. Zpravodajství má významnost a sledované země. Noviny mají období a příčinné vazby. | Jeden vstup **Události**. Zachovat rychlý proud se společnými filtry, vydání za období a roční kroniku. Titulek a zprávy země otevřou stejnou událost. Při návratu z mapy zachovat filtr a pozici. |
| **Žebříčky** vlevo, dole a v Deníku | Dosáhnout na tutéž tabulku a navázat srovnáním. Postranní i dolní zkratka mohou být užitečné, tři rovnocenná místa působí jako tři různé funkce. | Sloučit žebříčky, porovnání a trendy do **Srovnání**. Ponechat jednu stálou zkratku a přechody z konkrétních hodnot země. Při přechodu zachovat ukazatel, dvojici zemí a datum. |
| Výběr státu, lupa, Ctrl+K, kliknutí na mapu, název země v žebříčku | Vybrat území a vědět, zda se kamera přesune. Dnes lupa přesune mapu, horní seznam jen otevře detail. Název v žebříčku slibuje zobrazení na mapě a volá stejnou funkci jako horní seznam. | Zachovat hledání i seznam. Dvě jednoznačné akce **Otevřít detail** a **Přiblížit na mapě**. Ve výsledcích označit typ položky, například město, region, stát nebo událost. |
| Přepnutí státu v detailu | Uživatel chce srovnat například energetiku dvou zemí. Funkce výběru pokaždé nastaví Přehled. | Držet aktivní sekci, pokud ji druhá země má. U změny ze země na region nabídnout příslušný místní detail. Přechod z události může dál cílit na konkrétní sekci. |
| **Uložený stav**, levá **Časová osa**, deníkové období a přehrávání pořadí | Celosvětový archiv mění celý pohled. Rok kroniky, filtr vydání a měsíc žebříčku mění jen svou tabulku. | Globální datum držet u hodin. Lokální výběry označit „Jen tato tabulka“ nebo „Vydání do“. Při jediném bodě na časové ose vynechat neúčinný posuvník a obě šipky. |
| **Sledované země**, hvězda, filtry zpráv a výběr 2–5 zemí | Hvězda platí dlouhodobě na tomto zařízení. Zaškrtnutí v žebříčcích tvoří srovnání. Obě funkce mají účel. | Zachovat obě. Popsat trvalost a umožnit přidat sledované do srovnání. Při otevření zpráv ze sledovaných ukázat aktivní filtr a nabídnout jedním kliknutím všechny zprávy. |
| **Přehled světa**, žebříčky a seznam sledovaných | Přehled světa shrnuje celek. Při chybějící historii správně schová pořadí podle růstu. Součty vynechávají chybějící účty, ale údaj o pokrytí je jen obecnou poznámkou pod celou sadou. | Přehled světa ponechat. Vedle ukazatelů uvést období a pokrytí. U chybějících meziročních údajů uvést, kolik období už máme. |
| **Rychlý průvodce** a nápověda | Volba „Vyzkoušet“ otevře jinou část nástrojů. Tlačítko přímo zpět na daný krok chybí. Průvodce také nabízí sledování v prostředí, kde není dostupné. | Krok navázat na splnění úkolu a na funkce scénáře. Po návratu ukázat Pokračovat. Na telefonu nahradit pokyny pro Ctrl+K a najetí myší popisem dotykového ovládání. Slovníček zpřístupnit také u ukazatelů. |

### Dvě věci, které vypadají jako duplicita a mají zůstat

- **Hodiny a místní období** odpovídají na odlišné otázky. Hra může být 1. února, zatímco poslední uzavřený rozpočet patří lednu. Čtenáři pomůže věta „Leden 2000, zveřejněno 1. února“.
- **Stručná hodnota a její podrobný účet** mohou být na dvou místech. Podmínkou je stejná definice, jednotka a období. Zkratka má vést rovnou na odpovídající řádek detailu.

Viz [Spodní lišta](../web/src/App.vue), [levé nástroje](../web/src/observer/AtlasDesk.vue), [filtry zpráv](../web/src/DispatchPanel.vue), [Deník](../web/src/JournalPanel.vue), [časové řady a žebříčky](../web/src/CountryRankings.vue), [Kronika](../web/src/WorldChronicle.vue) a [vyhledávání](../web/src/observer/AtlasFinder.vue).

## Všechny sekce území

Při otevření Česka měla nabídka 14 položek. Po první uzávěrce jich bylo 15, přibyl Rozvoj. V Praze jsem potom prošel stejných 15 sekcí. Šestnáctá interní položka, detail bitvy, je kontextová. Je správné ji vyvolávat z příslušné události.

| Sekce | Pozorování | Co bych změnil |
| --- | --- | --- |
| **Přehled** | První čtyři hodnoty jsou dobře rozpoznatelné. Pod nimi následují trendy, rozpočet, vláda, celý volební blok, populační bilance a další ekonomická data. Po první uzávěrce zabral český obsah 1 598 px ve viditelné ploše 533 px. | Nahoru přidat „Od poslední uzávěrky“ s nejvýše třemi doloženými změnami, datem a odkazem na vysvětlení. Detail voleb, věkových měr a dodavatelů dát do odpovídajících sekcí. |
| **Ekonomika** | V českém panelu jsem po uzávěrce napočítal 24 nadpisů a rozbalovacích souhrnů. Daně, rozpočet, údržba, banky, měna a technologie tvoří jeden dlouhý sloupec. | Obsah rozdělit na produkci, životní úroveň, veřejné finance, obchod a měnu s bankami. Nahoru dát odkazy na tyto části a ponechat jednu rozbalenou podle zdroje návštěvy. |
| **Politika** | Výchozí viditelný text byl v Praze a Česku po uzávěrce totožný. Celostátní instituce dominují nad místními postoji a výsledky. U funkce „Předseda vlády“ v Přehledu stojí jméno strany. | V regionu otevřít místní preference a volby. Státní kontext jasně označit. Zobrazuje-li model příslušnost, napsat „Strana předsedy vlády“. Jméno osoby zobrazit jen tam, kde existuje. |
| **Diplomacie** | Rozbalovací řádek EU se přizpůsobí zemi. V českém panelu je ale až pod dlouhým seznamem bilaterálních vztahů. Praha má prázdnou Diplomacii s odkazem na stát. Údaje o organizacích, aliancích a obchodních fórech se místy překrývají. | V regionu bez místních záznamů stačí odkaz „Diplomacie Česka“. U státu nahoru umístit aktivní jednání a závazky. Jednu organizaci zobrazit jednou s odkazy na její konkrétní smlouvy. Pro země zapojené do EU ponechat stávající řádek. Při změně členství přidat zprávu s odkazem na něj. |
| **Armáda** | Česko má blok Námořnictvo se čtyřmi nulami a níže další řádek „Námořnictvo · 0“. Zpravodajská služba se stejnými hlášeními začíná zároveň Diplomacii i Armádu. | Potvrzenou absenci shrnout jedním řádkem. Rozlišit ji od neznámé hodnoty. Hlášení mít společná a ve druhé sekci zobrazit odkaz s počtem. |
| **Profil** | Obsah tvoří terén, dostupnost, klima, pokryv a náboženství, případně status a civilní správa. Název se plete s Přehledem. | Sloučit do rozbalovací části Přehledu „Území a obyvatelstvo“. Právní status ponechat nahoře, pokud mění interpretaci údajů. |
| **Rozvoj** | Populace, bydlení a zdravotní zátěž sousedí s nerosty, finančními riziky a reputací. Před prvním výpočtem celá položka mizí a mění pořadí dalších sekcí. | Zachovat stabilní místo pro dlouhodobý vývoj země. Vysvětlit, kdy bude první zpráva. Pro finance, řetězce a reputaci odkazovat na příslušný detail. |
| **Služby** | V úvodním stavu společná hláška nabízí volbu jiného regionu i čekání. Po uzávěrce česká tabulka uvádí 12 tras zdravotní péče, 11 s nulovým využitím. | Přejmenovat na **Školství a zdravotnictví**. Zvlášť uvést roční a měsíční dostupnost. Nejdřív ukázat využité a vytížené trasy, poté rozbalit zbylé. |
| **Bezpečnost** | Název může znamenat také obranu. Tři vnitřní sekce dávají dobrý smysl. U regionu se správně objevuje upozornění na celostátní kriminalitu. Volba měsíce mění tabulku, dvanáctiměsíční míra ale čte společný souhrn. | Použít **Veřejná bezpečnost**. Doplnit rok u měsíců a přesný konec období souhrnu. Zachovat současné otevření konkrétního případu z mapy. Doplnit posun na jeho řádek a snadný návrat. |
| **Daně** | Samostatná položka ukazuje několik sazeb a výběrů, saldo a odvody. V Praze se zobrazí státní hodnoty. Na začátku vypadá dosud neuzavřený výběr jako skutečná nula. | Zařadit pod **Ekonomika → Veřejné finance**. Původní vstup může být odkaz. Platné sazby ukázat hned, příjmy a saldo až za uvedené uzavřené období. |
| **Energie** | Roční výchozí hodnoty střídá po uzávěrce měsíční hlášení. Vedle fyzických TWh se ukazují modelové jednotky. Na trase Rogaland → Central Bohemia bylo vidět „58.84569027658048 / 60 jednotek“. | Označit „Výchozí rok“ a „Uzavřený měsíc“. Připojit popis dvojice dodáno a sjednáno. Omezit počet desetinných míst, oddělit fyzickou bilanci od modelových smluv. |
| **Potraviny** | V souhrnu Česka je po uzávěrce zásoba a pod ní dlouhý seznam tras. Praha navíc ukazuje výrobu, krytí poptávky, nedostatek a cenu. Nadpis „Food market“ i jednotka „food units“ zůstaly anglicky. | Za stát ukázat souhrn spotřeby, chybějícího a cenově nedostupného množství včetně potvrzené nuly. Vnitřní přepravu vynechat z národního dovozu. Zachovat jedinou jednotku jídla. |
| **Doprava** | Vedle výběru regionu v hlavičce existuje další výběr rozsahu dopravy. Infrastruktura na mapě a Terminály se hledají jinudy. | Jeden výchozí rozsah pro celé území. Druhý výběr pojmenovat jako porovnání, pokud má být nezávislý. Umístit sem síť, projekty, uzly i odkazy na mapu. |
| **Terminály** | Nabídka závisí na scénáři. Při chybějícím uzlu říká pouze „Vyberte region s civilním přístavem nebo letištěm“. U jediné možnosti se jméno opakuje ve výběru a nadpisu. | Vnořit do Dopravy. Při jednom uzlu vynechat výběr. Při nulovém počtu nabídnout konkrétní dostupné uzly v zemi, pokud existují. |
| **Turismus** | Užitečná vazba mezi lůžky, tržbami a přepravou. Národní a regionální tabulky poskytují jinou hloubku. Chybí snadný přechod od spoje k terminálu. | Ponechat při dostupných údajích. Uvést období a hlavní omezení, připojit odkaz na příslušný spoj. U nulových tržeb rozlišit domácí cesty a výpadek údajů. |
| **Detail bitvy** | Navigace přiřazuje bitvu vždy k Diplomacii. Vlastní návrat přitom pracuje i s jiným původem. | Zvýraznit skutečný zdroj a zachovat kontext návratu. V podrobnostech jasně oddělit vybraný historický den od posledního výsledku. |

Zdroje jsou [dostupnost sekcí](../web/src/App.vue), [pořadí navigace](../web/src/TerritoryNavigation.vue), [přehled vlády](../web/src/TerritoryGovernmentSummary.vue), [národní a místní politika](../web/src/PoliticsPanel.vue), [rozpočty](../web/src/EconomicPanel.vue), [bezpečnost](../web/src/PublicSafetyPanel.vue), [služby](../web/src/ServicesPanel.vue), [potraviny](../web/src/FoodPanel.vue), [terminály](../web/src/TerminalPanel.vue) a [společný panel diplomacie a armády](../web/src/SecurityPanel.vue).

## Čitelnost, telefon a ovládání

### Co je vidět na obou velikostech

- **Světlé téma mění barvu písma, tmavá plocha detailu zůstává.** [Styl detailu](../web/src/styles.css) má pevné pozadí a přechod. [Pravidla světlého motivu](../web/src/observer/atlas.css) přebarví text a část vnitřních ploch. V prohlížeči jsem na nadpisu Ekonomika naměřil barvu `#122f41` nad plochou `#15212b`, kontrast přibližně 1,17 ∶ 1. Problém zůstává při 100 % i 125 % velikosti textu. Každé ploše přiřadit společné proměnné pro její pozadí, primární a vedlejší text, okraj i zvýraznění. Začít hlavičkou, statistikami, grafy a tabulkami, pak prověřit rozbalené nabídky a stavy při najetí myší.
- **Hledání názvů má větší dopad než samotný překlad mapy.** Dotaz „Praha“ v českém prostředí selhal 1. ledna i 1. února. [Vyhledávání zemí](../web/src/observer/AtlasFinder.vue) už pracuje s českými jmény. Rozšířit stejný postup na města, regiony, názvy uzlů a jejich alternativní zápisy. Výsledek „Prague · Prague“ potřebuje popis typu a země. Při načítání rejstříku odlišit průběh od prázdného výsledku.
- **Příliš mnoho akcí v hlavičce země.** Vedle sebe jsou hvězda, zásah, zvětšení, posuvník šířky, typ území, datum a odkaz na mapu. Přednost mají název, skutečný rozsah, datum a zavření. Zvětšení a posuvník sloučit pod změnu velikosti. Hvězdu opatřit popiskem „Sledovat Česko“ i při otevření Prahy, protože sleduje stát.
- **Čas a nastavení.** Hodiny ve stavu pauzy či archivu ukazují technickou revizi. Tu přesunout k výkonu serveru. Místo ní zobrazit poslední uzavřený měsíc nebo stav před první uzávěrkou. Ponechat zřetelné označení archivu a jeho zablokované příkazy. V Nastavení oddělit osobní vzhled, mapu, zprávy a správu společného času. Volba správce „Pozastavit při zprávách“ působí na celý svět, proto má být u hodin se stavem, dokud platí.

### Co se mění na telefonu

| Pozorování při 390 × 844 | Doporučení |
| --- | --- |
| [Značky pohybu](../web/src/styles.css) mají pořadí vykreslení 4 až 5. Celá [lišta mapy](../web/src/styles.css) má 2. Na snímku tři kruhové značky leží uvnitř nabídky vrstev. | Izolovat vykreslování značek uvnitř kontejneru mapy. Ověřit i zvýrazněnou značku, rolování a ovládání dotykem. |
| [Lišta nástrojů](../web/src/observer/atlas.css) má obsah široký 466 px na dostupných 360 px. Je posuvná, vpravo ale mizí část ikon a textové názvy jsou skryté. Sbalené menu skrývá i lupu. | Ponechat vyhledávání natrvalo. Ostatní nástroje otevřít jako seznam s ikonami i názvy, seskupený podle účelu. |
| Hlavní navigace uvádí po Ekonomice Politiku. [Vodorovné gesto v hlavičce](../web/src/App.vue) vybírá podle jiného pořadí a vede do Energie v nabídce Další. | Pro tlačítka, gesta a klávesnici sdílet stejný seznam aktivních sekcí. Gesto mezi hlavními sekcemi nesmí bez upozornění přeskakovat do skryté skupiny. |
| V plném detailu při 125 % zabraly hlavička a dvě řady navigace 256 px z 844 px. V nejnižší poloze má panel nejvýše 280 px, ale mapa pod ním zůstává pro ovládání zablokovaná. [Ukázat na mapě](../web/src/App.vue) na telefonu zavře detail a zruší výběr. | Sbalený stav použít jako stručnou vizitku s návratem jedním klepnutím. Pokud je vidět mapa, umožnit orientaci v ní se zachovaným výběrem. Po návratu obnovit otevřenou část i pozici. |
| Malé ovladače a význam ikon. Tlačítko ± pro zásah mělo na počítači plochu jen 13 × 22 px. Hvězda na mobilu zhruba 30 × 28 px. | Rozšířit aktivní plochy bez nutnosti zvětšovat grafiku. Vedle změny stylu ukazovat vybranou položku i textově. U položek Další má zůstat zřejmé, že se dají přepnout. |

### Jazyk, typografie a grafy

| Příklad z českého rozhraní | Jednotný vzor |
| --- | --- |
| V [silných stránkách Česka](../web/src/observer/CountryPulse.vue) stojí „Korupce · 21.08“. Výpočet správně hodnotí nižší míru příznivě, slovní vyjádření vyzní opačně. | „Relativně nízká korupce“ a údaj, s jakými zeměmi se srovnává. Stejnou logiku použít u nedostatku jídla a vodního stresu. |
| [Graf odvětví](../web/src/observer/atlas.css) má kruhový otvor a hranatý vnější obrys. Pod ním následují dvojice kódů zemí bez samostatného názvu oddílu. | Vnější obvod oříznout do kruhu, případně použít skládaný pruh. Nad dvojice přidat „Hlavní dodavatelé“ s obdobím, měnou a názvy zemí. |
| „Česko přehled“, „Od 17 July 1998“, „Term began“, „1 měsíců“ | „Celé Česko“, „Od 17. července 1998“, „Začátek mandátu“, „1 měsíc“. Překládat celé věty s proměnnými včetně množného čísla. |
| „10,253,924“, „58.5%“, „45,448.34m CZK“ vedle „6,122 TWh“ | „10 253 924“, „58,5 %“, „45 448,34 mil. Kč“. Sdílet formát pro celé částky, zkrácené hodnoty, měny, procenta, znaménka i rozsahy. U sazeb rozlišit procenta a změny v procentních bodech. |
| „Establishing baseline“, „Public-service purchases“, „Food market“, „Změnit za kredity · Population“ | Použít stejný slovník v nadpisu, události, nápovědě, grafu i čtečce. Opačným směrem odstranit pevné české texty zásahů z anglického rozhraní. Vlastní jména ponechat tam, kde chybí spolehlivý místní název. |
| Graf HDP vykreslí pro jediný bod sloupec se stejným měsícem na obou koncích. V pořadí se zobrazuje „Vyberte graf pro celou historii“, i když ještě žádný graf není vidět. | Pro jediný měsíc stačí číslo a datum. Výzvu „Otevřít historii“ zobrazit na jednotlivých kartách s dostupnou řadou. Další body doplnit textovou změnou s intervalem. Nevyvozovat větší změnu ze strmější křivky na jiné stupnici. Přidat textový souhrn, zachovat tabulkovou alternativu. |

Základ už existuje v [lokalizaci](../web/src/observer/locale.ts) a [kalendáři správy účtů](../web/src/AccountDirectory.vue). Vhodné je kontrolovat také [nezpracované hodnoty smluv](../web/src/App.vue), [malé grafy](../web/src/observer/AtlasSpark.vue), [popis mapy](../web/src/MapCanvas.vue) a [čas](../web/src/ClockProgress.vue). Přístupný název mapy má sledovat skutečný podklad. Zachoval bych návrat klávesnicového fokusu, Escape a existující možnost vybrat region i bez myši.

## Účet, zásahy a správa

| Místo | Problém | Doporučení |
| --- | --- | --- |
| Přihlášení a účet | Tlačítko se po přihlášení změní na počet kreditů. Zůstatek funguje i jako jediný vstup k profilu a správě. Profil ukazuje technický identifikátor poskytovatele, vlastní útraty jsou jinde. | Přidat symbol účtu a popisek „Účet a kredity“. U zůstatku mít Moje útraty, pravidlo denního přídělu a čas další obnovy. Technické údaje schovat do podrobností. |
| Změnit za kredity, Zásahy hráčů, ± | Při pozastavené simulaci lze otevřít změnu i přes ±. Až uvnitř je sdělení o pauze. Host má pod podobným vstupem jen historii. V panelu „Czechia“ a „100 kr.“ vedle „Česko“ a „100 kreditů“ jinde. | Při pauze zpřístupnit historii a na místě vysvětlit nedostupnost změny. Hostovi a v archivu nabídnout „Historie zásahů“. Použít jednotný název země i kreditů. |
| Formulář změny | Vedle přímých kroků po 100 kreditech existují předvolby až do 100 000 a MAX. Částky vysoko nad zůstatkem jsou stále volitelné. | Zvýraznit cílové území, vybraný údaj, cenu a dostupný zůstatek. Nedostupné volby jasně označit. Zachovat potvrzení, ověření účtenky a ochranu před opakováním platby. |
| Správa účtů, pravidel a výkonu | Účty a výkon jsou pod profilem, společná pravidla zásahů se hledají přes detail jednoho státu. Panel výkonu ukazuje technické identifikátory světů. | Pod účtem správce sdružit vstupy do správy účtů, pravidel a výkonu. Ponechat lokální odkazy, návrat, vyhledávání i stránkování. Zobrazit název světa a čas poslední úspěšné aktualizace. |

Odkazy na [účet](../web/src/AccountPanel.vue), [zásahy](../web/src/InterventionPanel.vue), [platby](../web/src/InterventionPanel.vue), [správu účtů](../web/src/AccountDirectory.vue) a [výkon](../web/src/BackendPanel.vue).

## Původní návrh postupu

1. **Opravit jednotlivé chyby bez přesouvání nabídek.** Světlé téma, překryvy, hledání Prahy, evropské platby v souhrnu, definice HDP a popis období. Přidat test shody hodnot mezi Přehledem, Ekonomikou a žebříčky.
2. **Sjednotit ovládání.** Jedno místo pro vrstvy a předvolby. Jedny filtry událostí. Společný výběr zemí a ukazatele pro porovnání. Zachovat zkratky z konkrétního místa, pokud otevírají tentýž obsah se správným filtrem.
3. **Zkrátit navigaci území.** Začít třemi konkrétními přesuny. Profil do Přehledu, Daně do Ekonomiky, Terminály do Dopravy. Původní cesty ponechat jako přímé odkazy na odpovídající oddíl. U Česka by po první uzávěrce zůstalo 12 místo 15 samostatných vstupů. Další slučování ověřit na skutečných úkolech.
4. **Postupně sjednotit jazyk, přístupnost a prázdné stavy.** Rozlišit „0 potvrzeno“, „čeká se na první uzávěrku“, „údaj chybí“, „pro toto území se nesleduje“, „mimo výřez“ a „nepodařilo se načíst“. U posledního stavu nabídnout opakování. Užitečné regionální údaje mají přednost před celostátním souhrnem.

### Co má po úpravách projít při ověření

- Host v češtině najde Prahu přes obě jazykové varianty, otevře konkrétní region a pozná, která čísla platí za celý stát.
- Hráč si zapne občanské události bez záznamů, potom s aktivním případem. Dostane správný počet regionů i odkaz na případ. Po skrytí všech překryvů nezůstane žádná aktivní značka.
- Součet rozpočtu souhlasí u příjemce, plátce i země bez evropských toků. Volba měny změní pouze vyjádření částek. Každé pořadí odpovídá definici hodnoty v zemi.
- Přechod mezi dvěma státy v Energii zachová Energii. Návrat ze zprávy, srovnání nebo mapy zachová předchozí filtr. V archivu zůstane zřetelné datum a dostupné jsou jen již potvrzené údaje.
- Zkontrolovat hosta i správce, světlý a tmavý motiv, češtinu i angličtinu, 100 % a 125 %, krátkou i dlouhou historii. Ověřit klávesnicí, dotykem a čtečkou zvlášť.

## Rozsah kontroly

V oddělené testovací instanci jsem otevřel World 2000 k 1. lednu a po běžné uzávěrce ledna k 1. únoru 2000. V Edge jsem prošel všech 14 výchozích sekcí Česka a následně všech 15 dostupných sekcí Česka i Prahy. Další kontrolní pohledy zahrnuly Japonsko, Lucembursko, archiv, mapu, nástroje atlasu, zprávy, pět částí Deníku, účet, správu a dialog zásahů. Použil jsem rozměry 1 440 × 900, 1 280 × 720 a 390 × 844. Mobilní kontrola proběhla v okně prohlížeče, bez fyzického telefonu.

V kódu jsem prošel všech 53 komponent Vue a související styly, formátování, navigaci i vybrané datové výpočty. U podmíněných prvků, dlouhých časových řad, zvláštních historických stavů a ostatních scénářů vycházím z kódu. Neproběhlo skutečné externí přihlášení, platba, změna pravidel ani úplný průchod se čtečkou. Posouzení rozhraní je odborná kontrola bez pozorování dalších hráčů. Návrhy přesunů jsou doporučení. Chování hry jsem v rámci auditu neměnil.

<details>
<summary>Přehled 53 kontrolovaných komponent a vnořených pohledů</summary>

| Oblast | Komponenty ve web/src | Poznámka k detailu |
| --- | --- | --- |
| Mapa a ovládání | `App`, `MapCanvas`, `ClockProgress`, `AtlasDesk`, `AtlasFinder`, `AtlasGlyph` | Vedle vrstev zkontrolovat význam ikon, ukazatele, hledání, nastavení, přiblížení, čas a rozsah akcí. |
| Události a srovnání | `DispatchPanel`, `JournalPanel`, `WorldChronicle`, `CountryRankings`, `AtlasDashboard`, `AtlasSpark` | Událost, její příčiny a návrat z mapy mají držet tutéž zemi a období. U tabulkového a grafického pohledu používat stejnou definici. |
| Území a obyvatelstvo | `TerritoryNavigation`, `TerritoryOverview`, `TerritoryGovernmentSummary`, `TerritoryProfilePanel`, `CountryPulse`, `MigrationReports`, `SocietyPanel`, `DevelopmentPanel` | U migrace vedle kódu regionu uvést jeho název a období. U příčin zachovat otevření zdrojového rozhodnutí. Oddělit hlášenou událost od měsíčního součtu. |
| Politika a bezpečnost | `PoliticsPanel`, `PoliticalLife`, `PartyExplorer`, `PartyMap`, `PublicSafetyPanel` | Volební mapa již odděluje poslední sečtenou volbu od aktuálních preferencí a má výběr regionu i bez myši. Zachovat tento vzor. Při vstupu od konkrétní strany či regionu je rovnou předvybrat. |
| Hospodářství a služby | `EconomicPanel`, `MarketPanel`, `TradePanel`, `PowerPanel`, `FoodPanel`, `ServicesPanel` | Propojit hospodářský dopad sporu v Ekonomice s případem v Diplomacii. Odlišit akce měnící sdílený svět od přechodu na detail. |
| Doprava a cestování | `TransportPanel`, `TerminalPanel`, `PortDetail`, `TourismPanel` | V detailu přístavu jasně oddělit dopravu přes daný přístav a světový provoz. Při otevření trasy zachovat původní uzel i návrat. |
| Mezinárodní vztahy | `SecurityPanel`, `IntelligencePanel`, `NuclearAffairsPanel`, `CeasefirePanel`, `BattleHistoryChart` | Oddělit stav, historii a dostupné akce. Zachovat přepisy grafů tabulkou. U návratu z detailu zachovat předchozí filtry. |
| Vnořené přehledy obrany | `ArmyPanel`, `DefenseOverview`, `DefenseIndustry`, `StationsPanel`, `EquipmentIcon`, `EquipmentTable`, `FleetAccounts`, `FleetDetail`, `JourneyList` | Sloučit opakované souhrny. Podrobnosti nabízet podle dostupnosti. Zachovat názvy u ikon a vazbu mezi mapou a detailem. V porovnání vždy uvádět měsíc na obou stranách. |
| Účet a správci | `AccountPanel`, `AccountDirectory`, `BackendPanel`, `InterventionPanel` | Rozlišit osobní a společná nastavení, roli návštěvníka, oprávnění a stav světa. |

</details>

## Čitelnost mapy při pohybu

- Popisky států a regionů zkoušejí sousední polohy a ustupují důležitějším názvům. Značky armád hledají místo mimo zobrazené názvy. Údaj za celý stát má kotvu na jeho území.
- Při oddálení se blízké skryté souhrny mohou spojit pod tlačítkem s počtem položek. Enter otevře seznam jednotlivých armád s vlastními počty lidí. Výběr slouží k prohlížení, pohyb jednotek dál řídí simulace.
- Linie kontaktu vzniká ze společných úseků hranic regionů s rozdílnou kontrolou. U boje v jediném regionu může značka uvést podíl kontroly. Šrafování zachycuje stav správy. Diagram neurčuje polohu uvnitř regionu.
- Bojové značky odlišují aktivní boje a zásahy z posledních tří herních dnů. U hlášení bez určení regionu se zobrazí stát. Pohyb respektuje pauzu, omezení animací v systému, úsporný režim a nastavení hry.
- Vrstvy dopravy a energetiky používají šířku podle skutečně přepraveného množství. Každý druh toku má vlastní maximum a odmocninovou stupnici. Modré čárkované spojnice ukazují vytíženost průmyslových zásilek u vybraných přístavů. Čára vyjadřuje vztah mezi koncovými body, průběh plavby po moři z ní nelze vyčíst.

Scénář v [map-overlays.spec.mjs](../web/tests/map-overlays.spec.mjs) vkládá do odpovědi testovací konflikt. Ověřuje navigaci klávesnicí, geometrii předanou rendereru, procentní údaj i vypínání vrstev.
