# Svět 2000 · Zadání pro programovacího agenta

**Cíl** · Vytvoř geopolitickou simulaci v prohlížeči, ve které lze sledovat vývoj celého světa od 1. ledna 2000. Uživatel přibližuje politickou mapu, vybírá státy a regiony, mění rychlost času a zjišťuje, co se právě děje, proč k tomu došlo a koho to zasáhlo.

**Základní režim** · Pozorovatel. Všechny státy se rozhodují samostatně, i když je nikdo nesleduje. Po spuštění se svět může od reálných dějin odchýlit. Uživatel nemusí vydávat příkazy, aby vznikly volby, hospodářský růst, krize, spojenectví a změny hranic.

**Víceleté plánování a kontrola světa** · [Pravidla pro vlády, hospodářství, krize a války](calibration/world-planning.md) platí od generace 14 ve World 2000. Při přechodu na tuto generaci a na generaci 1 v laboratoři začíná nová pozastavená hra. Zůstatky kreditů a historie útrat zůstávají u účtů.

**Zobrazení výsledků** · Hráč vidí potvrzený stav a výsledky nejpozději k datu otevřeného pohledu. Rozhraní, jeho API, grafy a kronika nesmějí zpřístupňovat projekce budoucí produkce, daňového inkasa ani výsledků jiných ukazatelů a událostí. Z kalendáře lze zobrazovat termíny vyplývající z platných pravidel a přijatých rozhodnutí a také zaznamenané závazky. Předběžné propočty aktérů a oddělené kontrolní běhy slouží simulaci a internímu ověřování.

**Čas a další verze** · Nejpomalejší rychlost posune svět o jeden herní den za jednu skutečnou minutu. Přesná pravidla určuje oddíl 6.3. Pro pozdější přihlášení a zásahy za denní kredity připrav již v první verzi frontu příkazů a stabilní identifikátory. Účty, kredity ani hostovaná databáze nesmějí bránit spuštění lokálního světa.

**Priorita ekonomiky** · Ekonomické vztahy jsou povinnou součástí simulace od M1. U potvrzené změny daně ve výsledcích uzavřených období ukaž samostatně přímý dopad sazby a následnou reakci daňového základu. Každá země má vlastní měnu a měnovou politiku, případně je sdílí v měnové unii. Oddíly 4.2.7–4.2.13 popisují Lafferovu křivku, měnová rozhodnutí, ekonomické zákonitosti, dlouhodobý technologický růst a cestovní ruch. Před rozšířením světa ověř příslušné číselné scénáře v oddílu 5.

**Co předat programovacímu agentovi** · K tomuto zadání přilož jen tři soubory JSON. Všechny příklady, výpočty, pravidla a požadavky na vzhled jsou popsány přímo zde. Žádnou samostatnou webovou ukázku, obrázek ani skript k zadání nepotřebuješ. Uživatelské rozhraní vytvoř jako součást aplikace. Historická vstupní data pro skutečný svět získá agent podle oddílů 7 a 8.

| Příloha | Účel | Kdy ji načíst |
|---|---|---|
| `svet-2000-udalosti.json` | Schéma 2, 60 typů událostí včetně 12 nových z oblasti veřejného života. | Při importu pravidel. Podmínky a účinky mají implementaci v C# podle stabilního ID. |
| `svet-2000-scenare.json` | Schéma 1, 11 izolovaných testů s oddělenými vstupy a očekávanými výsledky. | Testy v CLI a CI. Výpočet daní, průběh dvou bitev a veřejný život lze ověřit bez prohlížeče. |
| `svet-2000-zasahy.json` | Schéma 1, šest návrhů kreditních zásahů. | Až od M8. Katalog je ve výchozím nastavení vypnutý. |

**Jak podle dokumentu pracovat** · Začni oddílem 1. Dodávej spustitelné etapy podle oddílu 2. Oddíly 3–9 popisují pozorovatelskou verzi a připravené rozhraní pro rozšíření. Oddíl 10 patří k pozdějším verzím s účty a zásahy. Na konci každé etapy aktualizuj přehled hotových funkcí, testů, známých zjednodušení a dalšího úkolu. Pokud máš čas jen na část etapy, zachovej funkční aplikaci a popiš přesný bod pokračování.

**Volný vývoj dějin** · Nové spuštění stejného scénáře může vést k jinému průběhu. Shodný výsledek dvou běhů je také v pořádku. Historie jedné uložené hry zůstává zachována. Pravidla náhody a obnovy popisuje oddíl 6.

**Přenositelnost mechanik** · Každý stát nebo region se stejnými relevantními podmínkami musí mít přístup ke stejné mechanice. Rozdíly vycházejí z výchozích údajů a dalšího vývoje světa. Výjimky vázané na totožnost státu jsou přípustné pouze v prokazatelně nezbytných případech. Budoucí historické události nesmějí v běžné hře vynucovat rozhodnutí, výsledek ani datum. Podmínky výjimek a ověření popisují [pravidla implementace mechanik](SIMULATION-RULES.md).

**Pevná hranice rozsahu** · Simuluj pouze státy a jejich regiony první správní úrovně (ADM1). V Česku je to 13 krajů a hlavní město Praha. Praha má stejnou úroveň jako Středočeský kraj a stojí vedle něj. V celostátním součtu se objeví právě jednou. Toto omezení platí pro výpočty, úložiště, mapu, API, zprávy, testy i budoucí rozšíření.

### Co do modelu patří

| Úroveň | Co má vlastní stav | Příklad v Česku |
|---|---|---|
| Stát | Ústava, vláda, představitelé, volební pravidla, měna, daně, rozpočet, obrana, diplomacie a smlouvy | Česko schválí změnu daně a určí datum účinnosti. |
| Region | Populace, pracovní síla, odvětví, ceny, suroviny, zemědělství, kapacita služeb, postoje, volební výsledky a dopady krizí | V Praze se změní náklady na bydlení, ve Středočeském kraji zaměstnanost. |
| Vazba mezi územími | Pouze souhrnné hodnoty, například objem obchodu, dojížďky, migrace, dostupnost spojení nebo důvěra | Mezi Prahou a Středočeským krajem denně dojíždí určitý počet lidí. |

- **Kraj je konečná úroveň.** Okresy, obce, městské části, jednotlivé domy, silnice a zařízení nemají vlastní simulační stav. Hlavní město má vlastní statistiky pouze tehdy, je-li samo jednotkou první úrovně. Jinde může mít na mapě značku. Stát bez použitelného členění funguje samostatně.
- **Bez mikrosimulace.** Nevytvářej domácnosti, obyvatele, firmy, farmy, školy, nemocnice, vozidla, jednotlivé cesty ani zásilky, a to ani skrytě na serveru. Věk, vyznání, vzdělání nebo odvětví mohou být samostatná krátká pole souhrnných hodnot. Nekombinuj je do typů lidí se samostatným rozhodováním.
- **Mapové značky.** Přístavy, letiště, armády, obchodní lodě a letadla jsou na mapě viditelné. Statické body a animované symboly čerpají údaje z území a vazeb. Kliknutím zpřístupní jejich souhrnný stav. Jednotlivým ikonám nepřiděluj samostatná rozhodnutí ani ekonomické účty.
- **Politická jména zůstávají.** Hlava státu, premiér, vedení stran a jejich mandáty jsou součástí politických záznamů. Nepotřebují osobní rozpočet, bydliště ani soukromý život. Strany, organizace a dohody popisují politická pravidla a vztahy mezi územími.
- **Přidání funkce** začni otázkou, kterou změnu uživatel uvidí v detailu státu nebo kraje. Uveď zdrojový ukazatel, pravidlo změny, zpoždění a test. Pokud funkce vyžaduje detailnější jednotku, nahraď ji regionální statistikou nebo ji vynech. Počet výpočtů se při stejném počtu regionů a vazeb nemá měnit s počtem obyvatel.
- **Jeden zdroj hodnoty.** U členěného státu se obyvatelé, produkce a další regionální součty odvozují z krajů. Celostátní dluh či členství v organizaci se eviduje jednou za stát. Státní ukazatel bez regionálních dat zůstává státní. V detailu kraje jasně označ, zda jde o údaj za celý stát.

**Závazné požadavky napříč etapami** · Použij .NET 11 a C# 15 pro backend. SQLite je jediná databáze pro všechny verze včetně budoucího hostovaného provozu s účty a kredity. V oddílu 6 je aktuální sestava technologií a postup ověření novinek. Od první etapy měř výkon a automaticky kontroluj čistotu kódu podle oddílů 6 a 9. Do globálního scénáře zahrň kompletní sadu dobových vlajek podle oddílu 3. V historickém zobrazení a v alternativních větvích musí být dostupné také dřívější hodnoty a výsledky. Nové příkazy lze provádět jen v aktuálním stavu oprávněné větve.

## 1. První úkol pro agenta

1. Projdi repozitář, jeho instrukce, existující technologie a testy. Backend vytvoř v C# na .NET 11 a ASP.NET Core 11. Pro vlastní backendové projekty použij net11.0 i při úpravě existujícího řešení. Klienta vytvoř ve Vue 3 s TypeScriptem. Uživatelské rozhraní bude česky, názvy v kódu anglicky.
2. Připrav malý lokální scénář se třemi smyšlenými státy, několika regiony, jedním vývozcem energie a dvěma odběrateli. Dvě země nech v testovací měnové unii a třetí dej vlastní měnu. Porovnej účinek změny daně v krátkém a dlouhém období. Použij tento svět pro kontrolu pravidel a účetnictví. Připrav také první skutečnou mapu světa a české kraje. Pokud zdroj chybí, ukaž rozsah náhradních dat přímo v aplikaci a pokračuj v práci na modelu.
3. Vytvoř první funkční průchod. Uživatel spustí čas, přiblíží Česko, klikne na Středočeský kraj a sleduje měsíční změnu zaměstnanosti, kupní síly a spokojenosti. Z detailu zjistí, která změna měla největší vliv. Po návratu na úroveň státu uvidí dopad na podporu vlády.
4. Přidej testovací výpadek dodávek z oddílu 5. Ukaž rozdíl proti běhu bez výpadku. Ověř správný chod kalendáře při různých rychlostech a obnovu uloženého okamžiku včetně rozpracovaných změn.
5. Zprovozni start jedním příkazem, automatické testy a stručné README. Pokračuj další etapou. Nepoužívej náhodně se měnící čísla jako náhradu dosud chybějícího modelu.

**Hlavní měřítko kvality** · Po deseti minutách sledování ukázkového scénáře při zrychleném běhu má uživatel umět vysvětlit alespoň jeden mezinárodní děj od příčiny v jedné zemi přes dopad v konkrétním regionu až po reakci vlády jiné země. Ke každé části musí jít dojít přímo z mapy nebo zprávy.

## 2. Pořadí vývoje

Každá etapa končí ukázkou v prohlížeči, testem bez uživatelského rozhraní, kontrolami kvality kódu a srovnáním výkonu s předchozí etapou. V M0 vytvoř výchozí měření. M0–M2 tvoří první hratelnou verzi pro pozorovatele. M0–M6 tvoří úplný pozorovatelský režim. Navazující M7–M8 jsou plán dalších vydání podle oddílu 10.

| Etapa | Co dodat | Jak ověřit dokončení |
|---|---|---|
| M0 · Čas a mapa | Globální mapa s přepínačem Politická / Fyzická / Kombinovaná, ukázka reliéfu, volba ukazatele a mapa hustoty obyvatel na testovacích datech, výběr státu a kraje, první vlajky, pauza, krok, rychlosti od 1 dne za minutu, lokální testovací svět, ukládání, měření výkonu a CI. | Při nejpomalejším tempu nastane první změna data po 60 sekundách. Kliknutí ve dvou úrovních otevře správné údaje. Po 366 dnech od začátku scénáře nastane 1. 1. 2001. Načtení vrátí svět do uloženého okamžiku. |
| M1 · Živá ekonomika | Základní populace, mapa HDP na obyvatele a nezaměstnanosti, změny ukazatelů s vazbou na události, práce, energie, výroba, ukázkové civilní přístavy a letiště s animovanými obchodními loděmi a letadly, školní a zdravotní kapacity, sezonní produkce a zásoby jídla v jedné jednotce, obchod, ceny, investice, měsíční bilance, výpočet HDP dvěma způsoby, dvě daně, Lafferova křivka, samostatná měna a testovací měnová unie, základ turistických toků a technologického růstu, veřejné služby, životní úroveň a zprávy. | Test z oddílu 5 propojí dva státy. Z grafu lze dohledat změny i jejich příčiny. Zásoby, peníze a obyvatelé se v účetních kontrolách shodují. |
| M2 · Politika | Volby, nástupnictví, mapa režimů a politických os, formální a skutečné pravomoci, podíly financování služeb a vlastnictví, reformy, vláda bez automatického přepisu režimu, základ kriminality, policie, soudů, protestů a nepokojů podle oddílů 4.1.3 a 4.1.4. | Ověř pokles výskytu při růstu evidence a pokojné shromáždění bez škod. Proběhne volební cyklus i předání moci bez voleb. V malých scénářích lze reformami dosáhnout obou bezstátních modelů i obnovit stát. |
| M3 · Svět roku 2000 | Import všech území dle registru scénáře, členění regionů, celosvětová fyzická mapa, dobové velké civilní přístavy a letiště, souhrnné údaje o terénu, jejich vliv na dostupnost a hospodářské vazby, vyznání, historické instituce, představitelé, organizace, měny, jaderná politika, smluvní postavení, záruky a všechny dobové vlajky. | Každé území lze otevřít. Ověř úplnost měnových oblastí, odchylky od historických měn a správné přiřazení vlajek i bez internetu. Report ukáže původ, pokrytí a nejistotu podle zemí i proměnných. Všechny státy se skutečně simulují. |
| M4 · Armády a mezinárodní vztahy | Složení armád, regionální vojenské značky, vojenské přístavy a letiště, personál a zálohy, rozpočty, civilní kontrola, obousměrné diplomatické vztahy, smlouvy, organizace, hlasování, sankce, jaderné odstrašení, diplomacie při krizích, války, regionální bitvy podle oddílu 4.3.1, příměří, mír a změny správy. | Přehraj příklad dvou bitev z oddílu 5. Ověř vliv terénu na tempo postupu mezi regiony, změnu počtu aktivních příslušníků i přechod k civilní správě. Ukaž částečné příměří, hlasování o návrhu a rozdíl mezi slíbenou a doručenou pomocí. Změna kontroly se promítne do mapy a účetnictví. |
| M5 · Dlouhý vývoj a krize | Demografie, migrace, 60 typů událostí včetně společenských krizí a dlouhodobých dopadů kriminality, školství, doprava, zdraví, šíření technologií mezi zeměmi, sezonní cestovní ruch, kombinovaná přeprava s tranzitem, úvěry, přechody mezi měnovými režimy, bankovní krize, veřejný dluh, zahraniční účty, suroviny, zemědělství, voda, katastrofy a obnova. | Projdou příklady v oddílu 5. Společná událost mění souhrnné hodnoty dotčených regionů právě jednou. |
| M6 · Ověření a vydání | Kalibrace, výkon, práce s historií, porovnání běhů, přístupnost, dokumentace zdrojů a pravidel. | Projde kontrolní sada z oddílu 9 včetně dlouhých běhů a měření na zdokumentovaném hardwaru. |
| M7 · Účty a sdílené světy | Registrace a přihlášení, přístup k vlastním a sdíleným světům, oprávnění, hostované nasazení se SQLite a historie účtu. | Dva uživatelé sledují stejný běh. Ovládat jej může jen oprávněný uživatel. Lokální režim zůstane nezávislý. |
| M8 · Zásahy za kredity | Denní příděl, katalog, náhled, rezervace, provedení a účetní historie. | Projdou scénáře oddílu 10.7, zejména dvojklik, souběžná útrata, půlnoc a obnova po pádu. |

Veď u každé funkce stav **skutečná data / odhad / testovací data / chybí** a samostatně stav implementace. Funkční model nad zkušebními daty nesmí dostat označení historicky ověřeno.

## 3. Co uživatel vidí

### Ovládání mapy

- **Svět** má jemně odlišené plochy států, čitelné hranice, názvy a tlumený oceán. Nad mapou je datum, pauza, krok o den, přechod k dalšímu měsíci a volba rychlosti. Nabídni **1 den za minutu**, 1 den za 10 sekund a 1, 7, 30 nebo 90 dní za sekundu. U pomalých rychlostí zobraz průběh dne a čas do příští změny data. Zobrazuj skutečně dosaženou rychlost. Při přetížení zpomal bez vynechání dne.
- **Po přiblížení** se zobrazí kraje, provincie či spolkové země. Větší přiblížení pouze zpřesňuje kresbu. Další administrativní vrstva se nenačítá. Kliknutí na značku města vybere příslušný region, případně přímo stát bez regionů.
- **Výběr** zachovej při posunu, změně vrstvy i během simulace. V detailu regionu ukaž cestu zpět ke státu. Uživatel může připnout dvě území pro srovnání a zapnout sledování země, regionu nebo konkrétního tématu.
- **Ukazatel** otevře vyhledávatelnou nabídku tematických map přímo nad mapou. Výběr změní zbarvení všech srovnatelných území. Sporné hranice zůstanou viditelné i při zapnutém ukazateli.
- **Dostupnost služeb** zobrazuj za celé kraje. Ukaž například pokrytí potřebné péče, kapacitu výuky, průměrnou dobu cestování a podíl obyvatel s dostupnou dopravou. Souhrnné vazby mezi dvěma regiony můžeš zvýraznit spojnicí.
- **Veřejný život** zobrazí probíhající shromáždění, stávky, nepokoje a stav dohod. U stejného tématu napříč kraji nabídni společný přehled a místní důsledky.
- **Mapy krizí a obživy** ukážou trvání bojů a místních příměří, přesuny obyvatel, nedávné pohromy, stav obnovy, odchylku výnosu od běžné sklizně, zásoby potravin a dostupnost základního koše. Přepínač „Dopady za hranicemi“ zvýrazní obchodní partnery, hostitelské regiony a dárce. U každé vazby uveď konkrétní změnu a její velikost.
- **Časová osa** nabídne návrat k poslednímu uloženému měsíčnímu přehledu a tlačítko „Zpět naživo“. Při prohlížení minulosti musí mapa, panel i zprávy ukazovat totéž datum. Změnu minulosti umožni až v samostatné kopii běhu.
- **Ovládání** na počítači využije postranní panel, na mobilu vysouvací spodní panel. Mezerník přepíná pauzu mimo textová pole pouze s oprávněním řídit běh. Informace dostupné po najetí myší musí jít otevřít i dotykem a klávesnicí.

### Přepínání politické a fyzické mapy

Přímo na mapě nabídni přepínač **Politická / Fyzická / Kombinovaná**. Výchozí je politická mapa. Zvolený podklad je nezávislý na tematické vrstvě, například konfliktech nebo zemědělství. Při přepnutí zachovej střed, přiblížení, výběr, otevřený panel, datum i rychlost. Volba podkladu nikdy nemění průběh simulace.

| Režim | Co uživatel uvidí |
|---|---|
| Politická | Plné barvy států, při přiblížení hranice a názvy regionů. |
| Fyzická | Stínovaný reliéf hor, hřbetů, údolí a náhorních plošin. Odliš nížiny, pouště, stepi, lesy, mokřady, led a sníh. Modře vykresli moře, řeky a jezera. Hranice a politické názvy lze ztlumit nebo vypnout. |
| Kombinovaná | Stejný reliéf a vodstvo, nad nimi průsvitné barvy států, výrazné hranice a volitelná vrstva konfliktů. Posuvník upraví krytí politické výplně. Řeky a popisky zůstanou čitelné. |

Na celé Zemi zobraz hlavní pohoří, velké pouště, významné toky a jezera. Při přiblížení doplň přítoky, menší vodní plochy a názvy přírodních celků. Rozliš pokryv povrchu barvou, členitost stínováním a dočasné jevy jako záplavu nebo sezónní sníh odlišnou kresbou s datem. Legenda vysvětlí použité značky. Umožni vypnout dynamické překryvy.

Kliknutí na řeku, les nebo pohoří otevře příslušný region, případně stát bez regionů. U společné hranice nabídni výběr obou stran. V panelu **Krajina** zobraz převládající povrch, podíly nejvýznamnějších typů krajiny, výškové rozpětí, dostupnost vody, aktuální omezení a jejich dopady. V detailu probíhajícího konfliktu zobraz fázi a postup v rámci celého dotčeného regionu. Procento postupu nevybarvuj jako přesnou polohu fronty.

### Tematické mapy podle ukazatelů

Uživatel si může například zobrazit HDP na obyvatele ve světě, přiblížit Česko, porovnat jeho kraje a na stejném místě přepnout na hustotu obyvatel. Při výběru politického režimu uvidí uspořádání celého státu. Všechny volby jsou dostupné přímo na mapě i na dotykovém displeji.

1. **Podklad** určuje, zda je vidět politická mapa, terén nebo obojí. **Ukazatel** určuje význam barev území. Aktivní ukazatel nahradí barvy států, hranice a názvy zůstanou. Na fyzickém a kombinovaném podkladu ponech jemné stínování, potlač barevnou výplň krajiny a zachovej čitelnost řek. Volbou **Bez ukazatele** obnov původní vzhled a průhlednost.
2. **Ukazatel** nabídne nahoře rychlé volby **HDP na obyvatele**, **Politický režim** a **Hustota obyvatel**. Další položky seskup podle témat. Hledání přijme i „HDP/obyv.“, „režim“ nebo „hustota“. U každé položky ukaž dostupnou úroveň a jednotku. Uživatel může často používané položky připnout.
3. **Území** nabídne **Automaticky / Státy / Regiony**. Automatická volba při přiblížení přejde na ADM1 společně s hranicemi krajů, pokud ukazatel tuto úroveň podporuje. Ruční volba dovolí zachovat srovnání států i při velkém přiblížení. Státní ukazatel vždy kresli za stát a zobraz „Pouze za státy“. Při návratu k regionálnímu ukazateli obnov poslední volbu úrovně. V regionální mapě označ místa bez dat nebo bez členění, nedoplňuj do nich národní průměr.
4. **Čas** nabídne u číselných řad **Hodnota / Změna za rok / Změna od vybraného data**. U režimů nabídni **Stav / Kde se změnil režim** s předchozí a novou kategorií v detailu. Zobrazení historie respektuje datum mapy a konkrétní větev simulace. Tlačítko „Zpět naživo“ zachová ukazatel.
5. **Detail** po najetí nebo klepnutí ukáže název, přesnou hodnotu s jednotkou, období, změnu a původ údaje. U regionu přidej srovnatelný celostátní údaj. Kliknutím otevři graf s vysvětlením hlavních změn. Z grafu nabídni opačnou cestu přes „Zobrazit na mapě“. Volba ukazatele zachová polohu mapy, výběr, datum i rychlost.

#### Nabídka ukazatelů

Následující nabídku doplňuj současně s příslušnými moduly. Každý údaj zobraz pouze na úrovni, pro kterou má model smysluplná data. Pro ukazatel vázaný na výběr nabídni nejprve konkrétní stát, surovinu, vyznání, odvětví či volby.

| Téma | Příklady map |
|---|---|
| Ekonomika a životní úroveň | HDP na obyvatele, růst reálného HDP, příjem obyvatel, kupní síla, inflace, nezaměstnanost, produktivita, dostupnost bydlení, využití kapacit, podíl vybraného odvětví na přidané hodnotě, investice vůči HDP |
| Politika a režimy | Politický režim, forma státu, hospodářské uspořádání, druhy vlastnictví, ekonomická svoboda, společenský progresivismus, politická soutěž, občanské svobody a ostatní osy z oddílu 4.1.1 |
| Obyvatelstvo a společnost | Hustota obyvatel, populační růst, porodnost, úmrtnost, přirozený přírůstek, saldo migrace na 1 000 obyvatel, podíl obyvatel ve věku 65+, spokojenost, podíl vybraného vyznání |
| Volby a vláda | Volební účast, vítěz posledních voleb, podíl hlasů vybrané strany, podpora vlády, důvěra v instituce. Výsledky stran porovnávej v rámci stejných voleb. |
| Veřejné finance | Dluh a rozpočtové saldo v poměru k HDP, sazba vybrané daně, skutečně vybrané daně v poměru k HDP, výdaje na veřejné služby na obyvatele, primární saldo a úroky vůči příjmům |
| Měna a zahraniční vazby | Měna a měnová oblast, režim kurzu, základní sazba, reálná sazba podle uzavřené inflace, odchylka od inflačního cíle, změna kurzu vůči zvolené měně, běžný účet vůči HDP, pokrytí dovozu rezervami v měsících, podíl nesplácených úvěrů |
| Vzdělání, zdraví a doprava | Podíl obyvatel s vybraným stupněm vzdělání, pokrytí poptávky po výuce a zdravotní péči, dostupnost dopravy, průměrná doba dojížďky |
| Zdroje, energie a technologie | Těžba vybrané suroviny, závislost na dovozu, pokrytí spotřeby energie, využívaná technologická úroveň odvětví, odstup od světové hranice, tempo zavádění, podíl výzkumu na HDP, pokrytí internetem |
| Cestovní ruch | Příjezdy, přenocování na obyvatele, sezonní obsazenost, cestovní příjmy a výdaje, podíl přidané hodnoty cestovního ruchu, země původu návštěvníků |
| Příroda a zemědělství | Dostupnost vody, odchylka souhrnné produkce jídla, zásoby jídla ve dnech spotřeby, zasažení katastrofou a postup obnovy |
| Kriminalita a policie | Odhad výskytu a evidované skutky podle kategorie na 100 000 obyvatel, míra oznamování, důvěra v policii, pocit bezpečí, počet policejních úvazků na 100 000 obyvatel, nevyřízené věci a čekání na soud |
| Veřejný život | Témata sporů, dny pokojných shromáždění, stávkové hodiny, dny nepokojů, stav závazků a dostupnost služeb |
| Mezinárodní vztahy a bezpečnost | Vztahy k vybrané zemi v obou směrech, podíl partnera na obchodu, členství v organizaci či alianci, politická správa, skutečná kontrola, konflikty, civilní kontrola armády, výdaje na obranu vůči HDP |
| Jaderná politika | Veřejně známé postavení států, účast na vybrané smlouvě, mezinárodní bezpečnostní záruky a diplomatické napětí spojené s vybranou krizí |

#### Jak počítat a vybarvit tři hlavní mapy

| Ukazatel | Pravidla výpočtu a zobrazení |
|---|---|
| HDP na obyvatele | Výchozí pohled používá roční reálný HDP ve společné měnové jednotce a stejných cenách dělený průměrným počtem obyvatel za stejné období. Uveď měnu, cenový rok a období. Použij posledních 12 uzavřených měsíců, pokud je řada úplná. Jinak nabídni poslední společný uzavřený rok s výslovným označením, při startu typicky 1999. Nezaměňuj tento údaj s příjmem obyvatel. |
| Hustota obyvatel | Počet obyvatel k vybranému dni vyděl rozlohou souše v km² v hranicích k témuž dni. U státu použij celkovou populaci a celkovou plochu. Vhodné výchozí hranice pásem jsou 10, 50, 100, 250, 500 a 1 000 obyv./km². Přesná mez patří do vyššího pásma. U velmi hustých území ukaž přesnou hodnotu i nad nejvyšší mezí. |
| Politický režim | Výchozí barva rozlišuje způsob výkonu moci v praxi, například soutěžní demokracii, omezenou soutěž, uzavřenou civilní vládu, vojenskou vládu, bezstátní uspořádání nebo rozpad správy. Jednotlivé třídy mají stálé barvy bez pořadí. Při nejednoznačném zařazení použij označení „Smíšené“ a vysvětli důvod. V detailu ukaž celý profil. Formu státu, hospodářské uspořádání a jednotlivé osy lze zapnout zvlášť, takže parlamentní monarchie může současně patřit mezi demokracie. |

#### Legenda a věrohodné porovnávání

- Legenda vždy popíše ukazatel, úroveň, jednotku, období a význam barev. Klepnutím na pásmo nebo kategorii zvýrazni odpovídající území a ukaž jejich počet. Výběr nesmí přepočítat hranice pásem. Přidej čitelný seznam hodnot dostupný klávesnicí a zřetelně odděl zvýraznění zvoleného území od vlastní barvy ukazatele.
- Pro číselné hodnoty používej odstíny od světlých po tmavé. Pro pokles a růst použij dvě barevné řady s neutrální nulou. Pro kategorie použij snadno odlišitelné barvy a názvy. Význam nesmí záviset pouze na rozlišení červené a zelené. Neznámý údaj, nepoužitelný údaj a skutečná nula musí být rozlišitelné i při zobrazení sporných hranic.
- Udržuj hranice pásem stejné při posunu mapy, přiblížení ve stejné úrovni i běhu času. Výchozí meze ulož v definici ukazatele. Pokud se změní úroveň nebo měřítko hodnot, ukaž novou legendu současně s barvami. Bez úplných srovnatelných dat zobraz „Nelze porovnat“.
- U sazeb zobrazuj rozdíl v procentních bodech, u indexů v bodech a u hustoty v obyv./km². U HDP na obyvatele zobrazuj procentní změnu proti kladné základně. Porovnávej shodně dlouhá období a stejnou metodiku. Při změně hranic použij údaje přepočtené na shodné území, jinak vyznač přerušení řady. Při absenci voleb nepřiřazuj účast 0 %.
- U absolutních objemů, například celkové těžby, použij kruhy s plochou úměrnou hodnotě. Pro poměry a intenzitu vybarvuj území. Pro směrové vztahy jasně uveď, zda jde o pohled vybrané země na ostatní, nebo ostatních na ni.

### Živá mapa obchodu a armád

Po otevření běžícího světa má být vidět, **kudy proudí mezinárodní obchod a ve kterých regionech jsou přítomné armády**. Nad politickou, fyzickou i kombinovanou mapu přidej panel **Pohyb a infrastruktura**. Podklad, barevný ukazatel a tyto překryvy se ovládají nezávisle. Uživatel si například ponechá zbarvení podle HDP na obyvatele a přes něj zobrazí dovoz a vývoz vybraného státu.

| Přepínač | Co se kreslí | Co otevře kliknutí nebo klepnutí |
|---|---|---|
| Obchodní lodě | Pohybující se siluety nákladních lodí na aktivních námořních spojeních. Směr přídě odpovídá směru toku. | Vývozce, dovozce, případný tranzit, hlavní zboží, přepravený objem, hodnota, zpoždění a změna od minulého období. |
| Nákladní letadla | Pohybující se ikony letadel na obloucích mezi velkými civilními letišti. Letadlo se otáčí ve směru pohybu. | Výchozí a cílové území, souhrnný letecký náklad, hodnota přepravy, využití kapacity a návaznost na obchodní bilanci. |
| Civilní přístavy | Kotva v kruhu, velikost podle významu. Odliš námořní a významné vnitrozemské přístavy. | Dobový název, stát, region, druh přístavu, hlavní civilní spojení a dostupné statistiky s uvedením územní úrovně. |
| Civilní letiště | Letadlo v kruhu, název podle přiblížení. Rozliš význam pro nákladní a osobní dopravu. | Dobové jméno, stát, region, doložené údaje o významu a související letecké obchodní toky. |
| Vojenské přístavy a letiště | Kotva nebo letadlo ve štítu se zřetelným obrysem. Obě kategorie lze přepínat samostatně. | Název scénářové značky, stát, region, druh, období platnosti a odkaz na přehled ozbrojených sil. |
| Armády | Značky pozemních sil, loďstva a letectva s vlajkou státu. Na souši jsou u regionu, námořní souhrn je u pobřeží nebo na kartě státu. | Stát, zastoupené složky, souhrnný počet osob, změna od minulého období, stav, náklady a související politické události. |

**Po přiblížení.** V celosvětovém pohledu ukaž největší civilní uzly, nejvýznamnější obchodní proudy a souhrnné vojenské značky států. Při přiblížení rozděl souhrny podle regionů, rozkresli méně významná spojení a doplň názvy. Při výběru státu upřednostni jeho uzly, partnery a armády i tehdy, když jde o malý stát. Ve výchozím přehledu zapni úspornou sadu všech těchto vrstev. Nabídni také předvolby „Obchod“, „Armády“, „Vše“ a „Skrýt překryvy“. Zapamatuj poslední uživatelovu volbu.

**Čitelnost.** Civilní, vojenské a smíšené využití odliš tvarem značky a textem. U společného letiště nebo přístavu použij jednu dělenou značku se dvěma záložkami. Při překryvu více značek otevři po klepnutí seznam. Skrytá značka musí být dohledatelná i ve vyhledávání státu. U vybraného toku rozjasni oba konce, ponech čitelné hranice a ostatní spojení dočasně ztlum. Území za značkou zůstane dostupné přes odkaz v kartě.

**Obchodní filtry.** Uživatel vybere vývoz, dovoz nebo oba směry, konkrétní surovinu, obchodního partnera, období a způsob dopravy. Tloušťka spojnice může vyjadřovat hmotnost nebo peněžní hodnotu, vždy s uvedenou jednotkou. Směr vyznač i šipkou. U obchodu v obou směrech použij dvě mírně odsazené linie. Legenda vysvětlí, že jedna animovaná loď či letadlo představuje proud zboží za období. Přesné údaje jsou v kartě toku.

**Příklad pro Česko.** Po výběru Česka a filtru „Dovoz po moři“ zůstane vidět zahraniční přístav, pokud jej český dovoz ve scénáři využívá. Námořní úsek končí u pobřeží, návazná pozemní doprava pokračuje přerušovanou čarou do českého regionu. Po výběru „Letecky“ se zvýrazní odpovídající vazby letišť. Při volbě předvolby „Armády“ se místo obchodních toků zvýrazní zastoupené vojenské složky a regionální značky vojenských letišť a přístavů, pokud se v dané zemi nacházejí.

### Co otevře kliknutí

| Pohled | Záhlaví | Co lze rozbalit |
|---|---|---|
| Stát | Dobová vlajka, název, režim, hlava státu, vláda, počet obyvatel a právě probíhající děje | Politický profil, mandáty a volby, daně a rozpočet, hospodářství, suroviny, výzkum, obrana, zahraniční vztahy a přehled regionů seřazený podle změny |
| Region | Název, stát, případná vlastní vlajka, populace, práce, kupní síla, spokojenost a tři hlavní změny | Krajina a její vlivy, demografie, vyznání, volby, výroba, bydlení, služby, doprava, sklizeň, krize, obnova a srovnání se státem |
| Bitva | Region, účastníci, jejich cíle, správce, stav, délka a změna převahy | Průběh po dnech, příčina obratu, místní dohody, rozpočet, dopady na obyvatele a srovnání s dalšími bitvami téže války |
| Ukazatel | Hodnota, jednotka, datum, změna za měsíc a rok, kvalita dat | Graf, způsob výpočtu, hlavní příčiny, související zprávy a vývoj proti ostatním regionům |

Na první obrazovce upřednostni změny. Záložky a srovnání načítej podle potřeby. Uživatel může sledovat dění v libovolném počtu států bez vlivu na výpočet času.

### Vlajky všech zemí a území

**Povinný rozsah** · Každý stát světa ve scénáři musí mít svou skutečnou vlajku platnou k 1. 1. 2000. Zahrň malé a ostrovní státy, závislá a autonomní území, regiony, zvláštní správy, sporné politické subjekty a mezinárodní organizace, pokud mají doloženou vlastní oficiální vlajku. U subjektu bez vlastní vlajky výslovně uveď tento stav. Případnou vlajku nadřazené správy označ názvem správce. Chybějící podklad není důkaz, že vlajka neexistuje.

- **Zobrazení** · Vlajka bude v záhlaví detailu, vyhledávání, seznamech zemí, porovnání, u původce zprávy, v diplomacii, hlasování, tabulkách účastníků konfliktů a ve výběru scénáře. U mikrostátů zachovej možnost výběru. Vedle vlajky vždy zpřístupni název subjektu.
- **Podoba** · Použij lokálně uložené ověřené SVG nebo odpovídající rastrovou předlohu, čitelné i bez přístupu k internetu. Zachovej originální proporce, barvy, symboly a průhlednost. Nepálský tvar nesmí být při zobrazení doplněn obdélníkem. Emoji nepoužívej jako zdroj vlajek. U znaků s detaily umožni otevřít větší náhled.
- **Identita a čas** · Vazba je na stabilní ID subjektu, roli vlajky, větev světa a interval platnosti s koncem mimo interval. Ukládej národní vlajku odděleně od vládní, vojenské a dalších variant. Pro běžné zobrazení zvol národní vlajku. Změna jména, vlády či kontroly území sama vlajku nemění. Historická zpráva používá datum události, aktuální detail datum simulace.
- **Alternativní historie** · Zahrň i doložené pozdější varianty jako dostupné předlohy. Zachovej výchozí vlajku, dokud ve hře skutečně nenastane změna. Při sjednocení, rozdělení či osamostatnění vyber schválený symbol, existující regionální vlajku nebo u zcela nového subjektu vytvoř původní jednoduchou SVG vlajku. Označ ji jako simulovanou a ulož ji do snímku světa včetně historie. Známou reálnou vlajku nikdy nenahrazuj vymyšlenou.
- **Původ a kontrola** · Ke každé předloze eviduj zdroj, datum ověření, autora, licenční podmínky, požadované uvedení zdroje, rozměry a hash obsahu. Historickou správnost ověřuj přednostně v dobových a oficiálních pramenech. SVG při importu zbav aktivního obsahu a vnějších závislostí. Pro nejasné případy ulož poznámku a připrav přehled k ruční kontrole.
- **Úplnost** · Vytvářej report podle registru scénáře se stavy „ověřeno“, „doloženě bez vlastní vlajky“, „simulovaná“, „chybí“ a „sporná varianta“. Ověř 100 % výchozích států a všech ostatních subjektů s vlastní oficiální vlajkou. Nevysvětlené absence, chybějící soubory, odkaz na cizí subjekt a dvě souběžné výchozí vlajky pro stejný účel blokují označení scénáře za kompletní. Kontaktní list s názvy a vlajkami využij pro vizuální kontrolu záměn.

**Příklad** · Ve výchozím světě zobraz Rwandu s vlajkou z období 1962–2001. Po posunu do roku 2002 nepřepínej vlajku pouze podle reálného kalendáře. V testovací větvi schval změnu a ověř, že původní větev i starší zprávy si ponechají předchozí variantu.

### Živé zprávy a vysvětlení

Zprávy sestavuj ze skutečných změn stavu pomocí českých šablon. Každá důležitá událost má místo, datum, dotčené subjekty, předchozí a novou hodnotu, příčiny, odkazy na související události a předpokládaný další krok. U odhadů budoucího dopadu uveď nejistotu. Běžné změny seskupuj do měsíčního souhrnu. Při volbách, vzniku státu nebo vypuknutí konfliktu lze čas automaticky pozastavit.

> **Ukázka simulované zprávy · Středočeský kraj · duben 2001**  
> Průmyslové podniky omezily směny. Nezaměstnanost vzrostla z 6,1 na 7,0 %. Hlavní příčinou byl výpadek dovozu energie. Vláda bude příští týden jednat o dočasné podpoře zaměstnanosti.  
> **Otevřít kraj** · **Proč se to stalo?** · **Zobrazit dovoz energie**

Po rozkliknutí „Proč se to stalo?“ ukaž konkrétní cestu přes dotčené smlouvy, zásoby, výrobu a pracovní místa. U nelineárního rozhodnutí vysvětli splněné podmínky a zvažované alternativy. Nezobrazuj smyšlené procentní podíly příčin.

## 4. Jak se má svět chovat

### 4.1 Obyvatelé, náboženství a politika

Základem každého regionu je počet obyvatel, narození, úmrtí a objem přistěhování a vystěhování za období. Věkové složení stačí vést v pásmech 0–14, 15–64 a 65+. Přechody přes hranice pásem odhaduj souhrnnými ročními toky z demografických dat. Odvoď z nich poptávku po vzdělání, práci a péči. Porodnost a úmrtnost reagují postupně na zdraví, věkovou strukturu a podmínky v regionu. Migrace reaguje na dostupnost práce, bydlení, bezpečí, dopravní dostupnost a pravidla státu.

Národnost, mateřský jazyk a znalost dalších jazyků eviduj odděleně podle regionů. Při změnách hranic zachovej místní obyvatelstvo. Přístup k práci a službám, práva a skutečné zacházení ovlivňují politickou reakci. Samotná identita nepředurčuje loajalitu. Podrobnosti uvádí [model národností a jazyků](COMMUNITIES.md).

Vyznání a obyvatelstvo bez vyznání eviduj jako podíly s případnou kategorií nezjištěno. Ukaž jejich vývoj vlivem migrace a pozvolné změny postojů. Politický vliv náboženství vychází z institucí, zákonů a měřených preferencí. Z vyznání automaticky neodvozuj volební volbu, riziko konfliktu ani ekonomické výsledky.

Režim slož z více vlastností. Eviduj formu státu, parlamentní či prezidentské uspořádání, způsob nástupnictví, politickou soutěž, nezávislost soudů a médií, decentralizaci, kvalitu správy a pravomoci jednotlivých funkcí. Parlamentní monarchie může mít svobodné volby. Prezident a premiér mohou být různé osoby i političtí soupeři.

| Situace | Rozhodovací pravidlo |
|---|---|
| Demokratické volby | Vyhodnoť oprávněné voliče a účast v regionech, programovou blízkost, výsledky vlády, kandidáty a regionální témata. Přepočítej hlasy na mandáty podle scénáře. |
| Parlament bez většiny | Hledej přijatelné koalice podle mandátů, programových ústupků a dosavadní spolupráce. Umožni menšinovou vládu s vnější podporou, úřednickou vládu či předčasné volby, pokud to systém dovoluje. |
| Prezidentský systém | Odděl volbu hlavy státu od zákonodárného sboru. Podporuj druhé kolo, omezení mandátů a případné veto podle ústavy scénáře. |
| Omezená soutěž nebo uzavřený režim | Podle pravidel probíhají omezené volby, vnitrostranická volba, jmenování nebo dědění. Sleduj podporu elit, legitimitu, protesty, reformy a nástupnické spory. |
| Změna režimu | Vyžaduj konkrétní sled událostí, například ústavní reformu, ztrátu podpory institucí či dohodnutý přechod. Zapiš, které pravomoci a termíny se změnily. |

V každém regionu stačí počet oprávněných voličů, účast a podíly hlasů stran či kandidátů. Rozděl platné hlasy a zaokrouhli je při zachování součtu. U celostátních voleb sečti hlasy před použitím celostátních pravidel. Pokud skutečné obvody leží pod úrovní regionu, použij popsanou aproximaci převodu na mandáty podle regionálních výsledků a viditelně ji označ.

#### 4.1.1 Politický profil země a regionů

Ukládej **konkrétní pravidla, podíly vlastnictví a pravomoci**. Označení režimu z nich odvozuj. Volba strany, která si říká komunistická, sama nepřevádí podniky do společného vlastnictví. Snížení daní samo neruší stát. Stejné zákony mohou mít rozdílný účinek podle toho, kdo je skutečně vykonává.

V detailu „Politický profil“ zobraz vedle sebe čtyři pohledy. Uživatel přepne mezi dneškem a libovolným uloženým obdobím a uvidí, které zákony nebo události změnu způsobily.

| Pohled | Co měří | Příklad rozdílu |
|---|---|---|
| Ústava a zákony | Kdo smí rozhodovat, jak se mění pravidla a jaká práva jsou zaručena. | Ústava dovoluje vznik opozičních stran. |
| Skutečná praxe | Kdo rozhoduje, jak se práva uplatňují, kdo vlastní podniky a poskytuje služby. | Opozice smí kandidovat jen v části regionů. |
| Program vlády a stran | Cílové hodnoty, konkrétní návrhy a nepřekročitelné podmínky pro koalici. | Vládní strana chce uvolnit společenská pravidla, koaliční partner má právo veta. |
| Preference obyvatel | Rozdělení názorů podle regionů, význam témat a míra neshody. | Průměr 50 může znamenat široký střed nebo dvě stejně velké skupiny na opačných koncích. |

**Oddělené osy** · Každou škálu 0–100 doplň definicí obou krajních bodů, složkami, datem a kvalitou dat. Vyšší číslo znamená více dané vlastnosti. Žádný směr automaticky nezvyšuje spokojenost, růst ani legitimitu.

| Ukazatel | Hodnota 0 | Hodnota 100 |
|---|---|---|
| Politická soutěž | Obyvatelé nemohou změnit vedení v otevřené soutěži | Rovné podmínky a reálná možnost vystřídat vedení |
| Omezení výkonné moci | Rozhodování bez účinné kontroly | Nezávislé soudy, kontrolní instituce a vymahatelná omezení |
| Občanské svobody | Téměř žádná svoboda projevu, sdružování a soukromí | Široká ochrana a reálná možnost práva uplatnit |
| Ekonomická svoboda | Velmi omezená možnost podnikat, uzavírat smlouvy a obchodovat | Snadný vstup na trh, možnost volby a předvídatelná pravidla směny |
| Společenský progresivismus | Důraz na zachování tradičních společenských norem | Široké přijímání změn rodinných rolí, osobních voleb a společenských zvyklostí |
| Decentralizace | Klíčová rozhodnutí přijímá jediné centrum | Většina pravomocí a vlastních zdrojů je místní |
| Přímá účast | Lidé rozhodují pouze přes zástupce nebo vůbec | Běžná závazná přímá rozhodnutí členů či obyvatel |
| Sekularita institucí | Náboženské autority mají konečné rozhodovací právo | Výkon veřejné moci je na vyznání nezávislý |
| Tržní koordinace | Produkce a příděly určuje společný plán | O produkci a přidělení rozhodují převážně směna a ceny |
| Přerozdělování | Malé přesuny zdrojů v rámci ekonomiky | Velké přesuny prostřednictvím daní, transferů či společných fondů |
| Civilní kontrola armády | Armádní vedení má poslední slovo v civilních věcech | Civilní autority účinně rozhodují o mandátu, rozpočtu a jmenování vedení |
| Otevřenost vůči zahraničí | Silná omezení zahraničních vazeb | Široká možnost mezinárodní spolupráce, obchodu a pohybu osob |

Pro **ekonomickou svobodu** zkus jako první herní index prostý průměr pěti stejně orientovaných složek. Jsou jimi vstup do podnikání, volnost smluv a cen, možnost obchodovat se zahraničím, jistota užívacích a vlastnických práv a možnost svobodně změnit práci či dodavatele. Hodnoty 80, 70, 90, 60 a 50 dávají 70. Pokud jediný monopol ve skutečnosti znemožňuje odchod zákazníka, sniž příslušnou složku praxe. Zdanění, objem veřejných výdajů a koncentraci vlastnictví zobraz vedle indexu samostatně.

U **progresivismu** vyhodnocuj samostatně rodinné uspořádání, genderové role, přístup k osobním volbám a přijímání společenských změn. U každého tématu eviduj směr postoje i to, zda jej instituce vynucují. Projev nesouhlasu se zákonem patří také do občanských svobod. Pokrok v technologiích a podíl věřících tento index přímo neurčují. Pro první verzi použij stejně vážený průměr čtyř témat. Pro každé téma popiš na stejné škále konkrétní referenční postoje v bodech 0, 25, 50, 75 a 100. Zachovej je napříč lety, aby se měřítko neposouvalo s veřejným míněním. Ukaž podrobnosti i při stejném výsledném průměru.

U vlastnictví sleduj za celá odvětví podíl soukromé, veřejné, družstevní a společné kontroly. U služeb použij podíly financování, rozsah povinných plateb, dostupnost alternativ a pokrytí potřeb. Každé úplné rozdělení sečti na 100 %. Osvojování nových pravidel mění praxi postupně podle kapacity správy.

#### 4.1.2 Příklady uspořádání, která mohou vzniknout

Následující názvy jsou vysvětlitelné popisy pro hráče. Kritéria jsou konvence simulace a lze je upravit. Jeden celek může mít současně několik označení, například „federální parlamentní monarchie · sociálně tržní ekonomika · společensky progresivní“. Rozlišuj oficiální název režimu a popis odvozený z praxe.

| Uspořádání | Rozhodující znaky v simulaci |
|---|---|
| Liberální demokracie | Soutěž o moc, vymahatelná práva a účinná kontrola výkonné moci. Ekonomický model zůstává otevřený. |
| Sociální demokracie | Demokratická soutěž, převážně tržní ekonomika, rozsáhlé veřejné služby a přerozdělování. |
| Demokratický socialismus | Skutečná politická soutěž a převládající společenská kontrola nad podniky přes družstva, regiony či veřejné instituce. |
| Tržní socialismus | Družstevní nebo společenské vlastnictví při převážně tržním stanovování cen. Může se překrývat s demokratickým socialismem. |
| Státní kapitalismus | Stát ovládá významné podniky, které obchodují na trzích, investují kapitál a sledují zisk. |
| Autoritářský tržní režim | Omezená politická soutěž při rozsáhlé soukromé ekonomice. Ekonomická svoboda se může lišit podle odvětví. |
| Vláda komunistické strany | Komunistická strana drží rozhodující moc. Uveď, zda hospodářství řídí plán, trh nebo jejich kombinace. |
| Centrálně plánovaný státní socialismus | Převládá státní vlastnictví a závazné plánování výroby, cen nebo přídělů. Sleduj nedostatky, přebytky a neformální směnu. |
| Komunismus jako teoretický cílový stav | Společné vlastnictví, odstranění trvalých vlastnických tříd, rozdělování především podle potřeb a zánik oddělené státní donucovací moci. Koordinační orgány mohou přetrvat. |
| Anarchokomunismus | Bezstátní síť samosprávných komunit, společná správa zdrojů, dobrovolné sdružování a přístup podle potřeb. Může zároveň splňovat předchozí popis. |
| Minarchismus | Stát si ponechává úzce vymezené funkce, zejména právo, soudy a obranu. Převládají soukromé smlouvy. |
| Anarchokapitalismus | Bez územního monopolu státu a povinného státního zdanění. Převládá soukromé vlastnictví, smluvní vztahy a dobrovolně financované služby včetně rozhodování sporů. Lze změnit poskytovatele. |
| Teokracie | Náboženské instituce mají závazné konečné slovo v zásadních politických otázkách. Samotná religiozita obyvatel nestačí. |
| Monarchie | Hlava státu nastupuje dynasticky. Rozsah pravomocí od ceremoniální role po absolutní vládu eviduj zvlášť. |
| Vojenská vláda | Nejvyšší politické rozhodování fakticky vykonává vojenská rada nebo armádní vedení. Velikost armády sama nerozhoduje. |
| Oligarchie nebo vláda korporací | Malý okruh vlastníků či podniků fakticky ovládá závazná rozhodnutí a omezuje vstup jiných aktérů. |
| Rozpad veřejné správy | Původní autorita ztratila kontrolu a zásadní funkce nemají stabilní náhradu. Samotný rozpad úřadů nesplňuje podmínky žádného dobrovolného bezstátního uspořádání. |

**Příklad klasifikace** · Pro první verzi znamená „převládající“ alespoň 60 % příslušných aktiv či toků. Přesně uveď jmenovatel. Pro vstup do popisné kategorie vyžaduj splnění všech jejích nutných podmínek a u spojitých veličin šestiměsíční trvání. Při poklesu pod 55 % po tři měsíce označení odeber. Právní zánik instituce, ztrátu nezbytné podmínky či převzetí pravomoci ukaž ihned. Pokud data nestačí, označ výsledek jako nejistý. Procentní prahy jsou laditelné návrhy.

#### Jak se uspořádání mění

1. Vláda nebo politická reprezentace navrhne konkrétní změnu. Ověř mandát, většinu, ústavní podmínky, financování a schopnost změnu provést.
2. Po schválení ulož datum účinnosti, cílové podíly a tempo přechodu. Při neúspěchu ponech původní pravidla. Odděl změnu vlády, přechod pravomocí a proměnu ekonomiky.
3. **Cesta ke komunismu** může vést přes růst společného vlastnictví, rozšíření rozdělování podle potřeb a převod pravomocí na samosprávu. Pro teoretickou bezstátní variantu musí zaniknout oddělená státní moc. Kontrolu vlastnictví posuzuj podle institucionálních pravidel a podílů v ekonomice.
4. **Cesta k anarchokapitalismu** může vést přes smluvní financování služeb, zánik povinného státního zdanění a zánik výlučné územní pravomoci státu. Sleduj možnost změny poskytovatele a faktickou dostupnost služeb jen jako souhrnné ukazatele.
5. Při zániku vlády ponech územní identitu pro mapu, dějiny a účetnictví. Pozastav pravomoci, které zanikly. Regiony dál počítají produkci a služby podle platných pravidel. U směny bez peněz eviduj fyzické objemy, pokrytí potřeb a nedostatek. Neexistující daň nebo měnový kurz zobraz jako nepoužitelné. Návrat státní moci vyžaduje nové oprávnění a schopnost vykonávat správu.

#### 4.1.3 Kriminalita, policie a spravedlnost

**Co má simulace vysvětlit.** V kraji po reformě roste počet evidovaných skutků, přesto se méně obyvatel setkává s kriminalitou. Na policii se obrátilo více lidí a vyřízení oznámení trvá déle. Hráč má z jediné karty zjistit, která část změny souvisí s výskytem, která s ochotou podávat oznámení a zda policie a soudy zvládají svou práci.

V M2 zprovozni měsíční bilanci na malém světě, tři odlišné zdroje informací a reakce vlády. V M3 načti dobové státní nebo regionální podklady. V M5 zapoj všech dvanáct nových událostí z oddílu 4.7, navazující společenské a hospodářské důsledky a dlouhodobou kalibraci. Používej souhrny za ADM1 nebo za nedělenou zemi. Nevytvářej osoby, jednotlivé spisy, stanice, policejní hlídky, soudní budovy ani pohyb po ulicích.

##### Co se stalo, co bylo ohlášeno a co ví veřejnost

| Vrstva | Co evidovat | Co ukazovat v detailu |
|---|---|---|
| Modelovaný výskyt | Odhad počtu skutků podle hlavní kategorie, období a místa. V simulaci jde o vnitřní veličinu, u historických dat o odhad s uvedenou nejistotou. | Přepínač „Odhad výskytu“, interval nejistoty, pokud je podložený, metoda a datum odhadu. |
| Oznámení a evidence | Unikátní oznámené skutky, jejich evidovaná část a samostatně doložené další evidované skutky bez předchozího oznámení. | Míra oznamování, podíl zaevidovaných oznámených skutků, zpoždění zveřejnění a změna metodiky. |
| Zkušenost obyvatel | Podíl respondentů se zkušeností za vymezené období, důvěra v policii a soudy, pocit bezpečí, reprezentativnost průzkumu. | Datum sběru i zveřejnění, sledovaná populace a územní rozsah. Osoba může mít více zkušeností. Podíl osob nelze bez dalšího přepočítat na počet skutků. |

**Rozsah kategorií.** Pro první verzi použij čtyři vzájemně se vylučující skupiny. Majetková kriminalita, násilná kriminalita, podvody a další hospodářská kriminalita, korupce a zneužití pravomoci. Při překryvu přiřaď jednu hlavní kategorii podle verzovaného převodníku. Vedlejší popisky nevstupují do součtů. Součet označ „sledované kategorie“, dokud nejsou podklady úplné. Organizovaný charakter lze evidovat jako překrývající se příznak, pokud údaj existuje. Změna zákonné definice nebo rozsahu evidence vytváří zlom ve statistické řadě.

**Měsíční vznik.** Začni od referenční roční míry na 100 000 obyvatel pro každou kategorii. Nezaměňuj evidovanou míru za odhad celkového výskytu. Pokud chybí podklad pro převod, ponech oddělený nejistý scénář a přiznej mezeru v datech. Státní souhrn se smí při rozdělení mezi kraje rozdělit právě jednou. Při chybějícím regionálním členění zachovej státní zdroj i označení odhadu.

1. Očekávaný měsíční počet je `průměrná populace × roční míra / 100 000 × podíl roku × relativní změna rizika`. Bez sezonnosti je podíl roku počet dní měsíce dělený počtem dní roku. Sezonní váhy za rok normalizuj na součet 1. Pro počet skutečných nových případů lze použít jeden souhrnný Poissonův los na kategorii a region. Při předepsaném počtu v testu se nelosuje. Počet skutků není omezen počtem obyvatel.
2. Vliv prostředí odvozuj ze změn proti vlastnímu referenčnímu období. Například u majetkové kategorie sleduj dlouhodobý výpadek reálných příjmů a financovanou prevenci, u podvodů použij ověřený mimořádný ekonomický šok a u korupce stav institucí a dlouhodobě nevyřešené střety zájmů. Nepoužívej stejnou rovnici pro všechny kategorie. Náboženství, národnost, politická opozice ani samotná účast na protestu nejsou vstupy rizika.
3. Jako výchozí herní aproximaci použij `cíl = clamp(1 + součet(váha × odchylka), 0,5, 2)`. Vstupní odchylky normalizuj do rozsahu −1 až 1. Kladné znaménko znamená vyšší hodnotu příslušné veličiny. Měsíčně uzavři čtvrtinu rozdílu mezi dosavadním násobitelem a cílem. Pro test majetkové kategorie je váha výpadku příjmů +0,30 a dostupnosti prevence −0,20. Při výpadku 0,4, zlepšení prevence 0,1 a počáteční hodnotě 1 vyjde cíl 1,10 a první měsíc 1,025. Nedoloženým vlivům dej při importu nulovou váhu. Událost s dočasným účinkem aplikuj zvlášť pouze po stanovenou dobu.
4. Udržuj samostatnou míru oznamování `p` a míru evidence oznámených skutků `q` v rozsahu 0–1. U p zohledni důvěru, dostupnost služby a zkušenost s vyřízením. U q zohledni definici, úplnost evidence a účinnost reformy. V testu může růst důvěry o 10 bodů na stupnici 0–100 zvýšit cílové p o 3 procentní body. Po každé uzávěrce přibliž p o čtvrtinu zbývajícího rozdílu. Výchozí úroveň vždy ukotvi k referenčnímu období. Stejný nárůst důvěry se znovu nepřičítá každý měsíc.
5. Z N skutků odvoď O oznámených a z nich E evidovaných. V živém běhu použij souhrnné binomické losy `O ~ Bin(N, p)`, `E ~ Bin(O, q)`. V početních testech použij místo losu předepsané hodnoty nebo očekávané počty. Pro další evidované skutky bez oznámení použij samostatný doložený souhrn J omezený na `0 až N − O`. Při chybějícím podkladu vykazuj dílčí pokrytí. Zvlášť ukaž neoznámené `N − O`, oznámené bez záznamu `O − E`, celkem evidované `E + J` a celkem mimo evidenci `N − E − J`. Tyto pohledy se částečně překrývají.
6. Datum skutku, evidence a zveřejnění mohou spadat do různých měsíců. Opožděné záznamy přenášej po souhrnných obdobích. Při každé opravě odliš přepis statistiky od nově přijaté práce. Opravená klasifikace sama nevytvoří další příjem případu, novou oběť ani dodatečnou škodu. Pro historický pohled nabídni „Tehdy zveřejněno“ a „Po opravách“. Vláda používá jen údaje, které měla v danou chvíli k dispozici.

##### Policie jako veřejná služba

| Oblast | Co se mění | Jaký rozdíl uvidí hráč |
|---|---|---|
| Správa a financování | Celostátní, regionální, smíšené nebo jiné uspořádání podle institucí. Skutečné výdaje na personál, vzdělávání, služby veřejnosti, prevenci a správu. | Kdo odpovídá za službu, kolik bylo schváleno a čerpáno, jak se liší pokrytí regionů. |
| Personál | Přepočtené úvazky, volná místa, nástupy po dokončení přípravy, odchody a dočasné absence. | Změna rozpočtu může nejdříve otevřít místa, teprve dokončená příprava a skutečný nástup mění dostupnou kapacitu. |
| Kvalita služby | Dostupnost pro veřejnost, čekání na vyřízení věcí, převis práce, přístup k pomoci poškozeným, dostupnost nezávislého přezkumu. | Vyšší počet žádostí může prodloužit čekání i v regionu se zlepšující se důvěrou. |
| Odpovědnost | Přijaté, otevřené a uzavřené stížnosti, závěry přezkumu, provedená náprava, právní ochrana a politické zásahy do nezávislosti. | Odděl oznámení, potvrzené pochybení a splnění nápravy. Samotný nárůst stížností nevypovídá o vině. |

**Výchozí nastavení pro malý testovací svět.** U události `fraud_wave` zvyš očekávaný počet nových podvodů po dva dotčené měsíce o 15 % proti průběhu bez této události. Původní škody do výpočtu znovu nepřidávej. U `reporting_reform` posuň cílové p o 5 procentních bodů, nejvýše na 1. U `police_attrition` připadá mimo běžné odchody jednorázově 5 % ze zbývajících obsazených úvazků. U `justice_capacity` počítej nejvýše s 10% přírůstkem kapacity na tři měsíce podle skutečného krytí. Přezkum stížností má v tomto scénáři lhůtu 30 dní. Při změně metodiky založ novou verzi řady, bez podloženého přepočtu neměň staré počty. U všech událostí respektuj zvlášť prodlevu do účinnosti z katalogu. Hodnoty jsou laditelné parametry testovacího světa.

**Personální bilance.** Koncové obsazené úvazky odpovídají počátečnímu stavu plus dokončeným nástupům a čistým přesunům po odečtení odchodů. Rozliš počet osob a přepočtené úvazky. Přesun mezi kraji musí mít protistranu. Nerozdělenou státní administrativu připočti jen jednou. Mzdové výdaje účtuje modul financí a zaměstnanost modul práce. V režimech bez centrální policie ulož dostupnost analogických služeb, způsob financování, dohled a řešení sporů podle oddílu 4.1.2. Chybějící státní statistika nepředstavuje nulovou kriminalitu.

**Vyřizování případů.** Pro první verzi přiděl každému přijatému skutku jednu standardní pracovní jednotku. Při importu odliš metodiky počítání spisů a skutků. Přepočet používej jen s doloženou definicí. Eviduj celkovou bilanci a několik měsíčních skupin podle stáří otevřených věcí. Jednotlivý spis ve světě nevzniká.

- `Kapacita = podlaha(úvazky určené k vyřizování × měsíční výkon na úvazek × disponibilita)`. Disponibilita je podíl 0–1. Při převodu již očištěných úvazků absence znovu neodečítej. Celkový součet rozdělených úvazků nesmí překročit obsazený stav.
- `Uzavřeno = min(počáteční zásoba + nově přijaté věci, kapacita)`. Konečná zásoba je počáteční plus nové minus uzavřené. Na testovací cestě vyřizuj nejprve nejstarší souhrny. Poměr uzavřených věcí k novým může přesáhnout 100 %, když se snižuje starší zásoba. Při nulovém příjmu je poměr neurčený.
- Rozděl uzavřené věci na objasněné a ostatní. V živé simulaci odhadni podíl z časově srovnatelné místní historie příslušné kategorie. Ověřené změny kvality služby jej mohou s prodlevou upravit. Procedurální uzavření samo neznamená objasnění. Ukaž podíl konkrétní měsíční skupiny objasněný do 12 měsíců. Příliš mladou skupinu označ jako neuzavřenou. Státní podíl počítej z celkových čitatelů a jmenovatelů.
- Pro první společný model reprezentuje předání soudu pouze podmnožinu objasněných věcí po příslušném rozhodnutí. Předání může být opožděné. Soudy mají vlastní zásobu, ostatní příjem, kapacitu, délku vyřízení a nezávislost. Uzavření věci na policii, předání soudu a pravomocný výsledek jsou různé okamžiky. Umožni rozhodnutí bez odsouzení a pozdější opravu. Náklady přezkumu, odškodnění a případné náklady výkonu trestu mají vlastní období.
- **Důvěra a legitimita.** Pracuj s oddělenými hodnotami důvěry v policii, soudy a vládu. Vývoj závisí na zkušenosti se službami, doložených pochybeních, dostupnosti přezkumu a skutečně provedené nápravě. Při uzávěrce uplatni pouze nové příspěvky a postupné odeznívání starých. V testu jednorázový příspěvek −8 bodů s poločasem šesti měsíců ponechá po půl roce −4 body. Opakované zveřejnění stejné zprávy nic znovu neodečte. Za samotný počet zatčení, oznámení či pokut nepřidávej body.

#### 4.1.4 Pokojné protesty, stávky a nepokoje

**Jedno téma může mít několik podob.** Například zdražení dopravy vyvolá petici ve dvou krajích, v jednom proběhne pokojné shromáždění a ve druhém se vyjedná úprava jízdného. Ve třetím kraji může vzniknout stávka bez shromáždění. Samostatný incident v jednom regionu nezmění povahu ostatních akcí. Pro každý stav uměj vysvětlit vznik, aktuální požadavek, reakci odpovědné instituce a důvod ukončení.

| Podoba dění | Co udržovat | Co se může změnit |
|---|---|---|
| Nespokojenost a petice | Konkrétní důvod, zasažené regiony, odpovědná úroveň vlády a termín odpovědi. Použij existující událost `local_petition`. | Politická váha tématu, otevření rozpravy, přijetí či odmítnutí návrhu. |
| Pokojné shromáždění | Dny konání a interval odhadu účasti. Ukaž rozdílné odhady a důvěryhodnost zdrojů. | Reakce institucí a veřejnosti. Samotná účast nevytváří trestné činy, zranění, škody ani výpadek výroby. |
| Stávka | Dotčené odvětví, plánované hodiny, skutečně neodpracované hodiny a překryv s jinými omezeními. | Změna dostupné práce a odvozený dopad na služby nebo produkci. Konec stávky může předcházet dohodě o mzdách. |
| Nepokoje | Samostatný záznam o doloženém závažném narušení, začátek a konec, skutečný rozsah škod, přerušení služeb a potřeba péče. | Pomoc zasaženým, výdaje na obnovu, nezávislé posouzení událostí, změna důvěry a veřejná debata. |
| Jednání, dohoda a následná kontrola | Přijaté závazky, náklady, odpovědná instituce, termín a skutečné plnění. | Splnění, dílčí plnění, prodloužení, nové projednání nebo trvající spor. Podpis dohody sám neobnoví službu. |

**Životní cyklus.** Odděl stav požadavku `otevřený → v jednání → přijatý závazek → splněný` od jednotlivých akcí s vlastní dobou platnosti. Připusť zamítnutí, stažení nebo znovuotevření. Dílčí dohoda ukončí jen příslušnou část. Stav požadavku má nejvýše jeden otevřený záznam pro stejný původ, téma a území. Jedna celostátní změna má společné ID a krajské projevy. Při dlouhém průběhu se evidují intervaly a souhrny. Součet odhadů účasti za jednotlivé dny uváděj jako účastnické dny, ne jako počet unikátních obyvatel.

**Kdy se něco stane.** Kdykoli se zhorší dostupnost bydlení, reálné mzdy, zaměstnanost, cena základních služeb nebo se objeví spor o výsledek voleb či zveřejněné pochybení, vyhodnoť příslušné téma. Pro pomalé změny lze v první kalibraci použít tři po sobě jdoucí měsíce zhoršení proti předchozí roční úrovni. U jednorázové události vycházej přímo z jejího data. Bez dostatečné historie dlouhodobý spouštěč označ za nedostupný. Otevřený problém může skončit odpovědí úřadu a nemusí přerůst ve veřejnou akci.

1. Nejprve obsluž známé termíny, schválená rozhodnutí, dohody a jejich plnění. Naplánovanou akci nezkoušej znovu náhodně vytvořit. U ostatních způsobilých náhodných podnětů použij výhradně katalog z oddílu 4.7 a společnou pravděpodobnostní logiku oddílu 4.6. Již existující stávka, opatření ani přijatá dohoda se nelosují podruhé.
2. Pro nepokoje požaduj vlastní potvrzený závažný podnět s ID a vazbou na stejné místo a čas. Samotné množství účastníků, popularita protestu, nízká důvěra nebo existence stávky tuto podmínku nesplňují. Pokud vstup již dokládá samotnou epizodu nepokojů, zapiš ji přímo a vynech los. Nově simulovaný výskyt je samostatná epizoda a nenásobí škodu původního podnětu. Přechod k občanské válce vyžaduje nezávislé splnění pravidel oddílu 4.3.
3. U každé epizody eviduj datum dalšího přezkumu. U umělého příkladu nastav přezkum další den. Jestliže skončilo narušení a nepřišlo potvrzené prodloužení, ukonči aktivní epizodu. Přetrvávající následky i otevřený spor zůstávají. Ve státě počítej zvlášť kalendářní dny s alespoň jedním výskytem a součet zasažených regionálních dní. Při dvou zasažených krajích ve stejný den vyjde 1 a 2.
4. Podle oddílu 4.5 může odpovědná vláda nabídnout jednání, přezkoumat rozhodnutí, změnit harmonogram reformy, poskytnout rozpočtově krytou cílenou pomoc, přijmout nezávislou kontrolu nebo požadavek odmítnout. Rozliš pravomoci samosprávy a státu. Každá volba má cenu, politickou podporu, termín a důvod. Při termínu nejdřív zaúčtuj skutečné splnění. Zbytek eviduj jako nesplněný závazek. Změna kabinetu sama dluh ani slib nemaže.
5. Vliv režimu vyjadřuj prostřednictvím skutečné svobody shromažďování, nezávislosti médií a soudů, možností odvolání a veřejné kontroly. U omezování práv zaznamenej rozsah, dobu trvání, přezkum, důsledky pro legitimitu a možnou diplomatickou reakci. Odděl veřejně hlášený počet akcí od odhadované účasti a spokojenosti. Nízký počet veřejných zpráv nedokládá spokojenost. Podmínky zákonnosti posuzuj odděleně od průběhu akce.

##### Důsledky pro ostatní části světa

- **Ekonomika a rozpočet.** Od odpracovaných hodin odečti jen dosud nezahrnutý výpadek. Dva důvody absence ve stejných hodinách zúčtuj jednou. Odkloněný majetek, zničený kapitál, zpožděné služby, náklady péče a náklady obnovy veď odděleně. Odcizená částka se celá automaticky neodečítá od HDP. Podvod v rozpočtu upraví konkrétní dostupné prostředky. Obnovenou část zaúčtuj až po skutečném vrácení.
- **Zdraví a bezpečí.** Nová potřeba péče patří do zdravotnictví. Při překryvu s katastrofou nebo válkou deduplikuj společný zdroj. Pocit bezpečí reaguje postupně na zkušenost obyvatel i důvěryhodné zprávy. Při přepočtu vycházej z počtu zasažených, délky a dostupnosti pomoci. Po skončení události může pocit bezpečí zaostávat za obnovou služeb.
- **Migrace, turistika, investice.** Trvalejší změnu pocitu bezpečí promítni do atraktivity kraje při příští uzávěrce. Jednorázová zpráva nemá plošně snížit příjezdy do všech krajů. Při skutečném výpadku kapacity použij již existující omezení dopravy nebo ubytování. Vyčísli rozdíl mezi změnou poptávky a nedostupnou kapacitou.
- **Volby, politická stabilita a rozpočet.** Nespokojenost mění důležitost tématu a hodnocení odpovědné instituce. O volebním dopadu rozhoduje program, důvěra a skutečný výsledek politiky. Zhoršení může podpořit opozici, vést k výměně ministra nebo změně rozpočtu. Jediná událost sama nepřepíše vládu, režim ani podporu všech voličů.
- **Návrat k běžnému provozu.** Při skončení omezení uvolni jen jeho zbývající dočasný vliv. U trvalé škody vyžaduj financovanou obnovu. Při více souběžných příčinách ukaž známý překryv. Při nejistotě nabídni rozpětí místo vymyšleného přesného rozdělení.

##### Co uvidí hráč

Na kartě **Bezpečnost a veřejný život** nabídni přehled „Co se změnilo“, záložky „Kriminalita“, „Policie a soudy“ a „Protesty a dohody“. Graf má samostatné řady pro odhad výskytu, evidenci a důvěru s vlastními jednotkami. U bodu ukaž rozdíl proti srovnatelnému období, metodické změny a příčinu. Kliknutím na epizodu otevři požadavek, časovou osu, odpovědi, rozpočet a plnění závazků. U uzavřeného případu zachovej historii i po změně územní správy.

Pro mapu počítej roční míru jako součet skutků za posledních 12 uzavřených měsíců dělený průměrnou populací téhož období a násobený 100 000. U kratší historie zobraz časové pokrytí a počet za skutečné období, případný přepočet označ jako odhad. Státní míru počítej ze součtu skutků a odpovídající populace. U nulového jmenovatele zobraz nedostupnost. Malé základy, nesrovnatelné definice a neúplné pokrytí viditelně označ. U mapy protestů rozliš symboly petice, pokojné akce, stávky, nepokojů a jednání. Stav vyjádři také textem, bez bodů pro jednotlivé osoby či policejní stanice.

> **Ukázka simulované zprávy · Severní kraj**  
> Policie eviduje o 35 % více skutků. Podle modelu jejich výskyt klesl o 10 %. Obyvatelé nyní hlásí šest z deseti případů, dříve hlásili čtyři. Počet otevřených věcí vzrostl z 220 na 286. Kraj projedná, jak zkrátit čekání na vyřízení.

### 4.2 Hospodářství, daně a měna

**Smysl modelu** · Uživatel má z mapy zjistit, proč se jedné zemi daří, jiná se potýká s nedostatkem zboží a v další roste HDP, zatímco reálné příjmy obyvatel klesají. Každou změnu musí jít vysvětlit přes konkrétní objemy, ceny, rozhodnutí, rozpočty a časová zpoždění. Hospodářství se uzavírá měsíčně. Denně se zapisují jen splatné události, rozhodnutí a časově citlivé změny.

#### 4.2.1 Rozsah a postup vývoje

| Etapa | Jak podrobný model stačí | Podmínka pro další krok |
|---|---|---|
| M1 | Potraviny, energie, průmyslové zboží a souhrn služeb. Práce, zásoby, regionální výroba, obchod, spotřeba, investice, ceny, daň z příjmů a DPH. Vlastní měny, rozhodování měnových autorit, jednoduché rozpočty a test pružnosti základu daně z příjmů. Zavádění znalostí a přenocování na zkušebních datech. | Vysvětli výpadek energie, změnu produkce, cen, daňových příjmů a životní úrovně. Ověř fyzické a peněžní bilance. |
| M2–M4 | Politická rozhodnutí o sazbách, vlastnictví, veřejném financování a regulaci. Skutečné počáteční hodnoty, obchodní dohody, cla, sankce a změny hranic. | Stejný šok má odlišnou odezvu podle dovozní závislosti, rezerv, institucí a rozhodnutí vlády. |
| M5 | Další suroviny, změny měnových režimů, plný model cestovního ruchu a technologického růstu, bankovní sektor, investiční zpoždění, úvěrový cyklus, veřejný dluh, platební bilance, hospodářské krize a zotavení. | Uzavři hospodářství i přes recesi, změnu měny, úvěrovou krizi či přerušení obchodu. Nesmí samovolně mizet zboží, pohledávky ani dluhy. |

**Region** vede souhrn za zemědělství, těžbu, energetiku, průmysl, stavebnictví a služby. U aktivního odvětví stačí kapacita, pracovní místa, produktivita, zásoba kapitálu, využití, nutné vstupy, objem produkce, náklady a investice. **Stát** vede rozpočet, daňová pravidla, domácí úvěry, měnovou politiku podle svých pravomocí, dluh a zahraniční účty. **Vazba** uchovává objemy, ceny, zpoždění a smlouvy mezi územími. U nečleněného státu počítej regionální veličiny přímo za stát.

Používej jen aktivní kombinace území, odvětví a produktů. Obchoduj zejména přes existující vazby. Kandidáty nových obchodních partnerů obnovuj občas nebo po velkém výpadku. Rozpočet obyvatelstva, banky i výrobní sektor představují souhrnné účty. V simulaci nevzniknou domácnosti, jednotlivé podniky, banky ani jednotlivé úvěrové smlouvy.

**Jednotka jídla** · Jídlo tvoří v modelu jedinou souhrnnou položku. Výrobu, potřebu, spotřebu, zásoby, dovoz, vývoz, přepravní kapacitu i pomoc eviduj ve stejné abstraktní jednotce. Cena vyjadřuje hodnotu jedné takové jednotky a dostupnost podíl pokryté potřeby. Dobové údaje použij k odhadu souhrnné bilance na společné škále pro propojené regiony. Členění zdrojů podle plodin či výrobků patří do kalibračních podkladů.

#### 4.2.2 Měsíční uzávěrka a výroba

1. **Otevření měsíce.** Načti konečné zásoby a finanční stavy minulého období. Uplatni platné daně, smlouvy a omezení. Omez dostupnou kapacitu podle doby trvání poruchy. Deset dní výpadku v třicetidenním měsíci se při rovnoměrné výrobě projeví v jedné třetině měsíční kapacity.
2. **Plán poptávky.** Vycházej z posledních dostupných příjmů, objednávek, cen, rozpočtů, zásob a očekávání. Odděl spotřebu obyvatelstva, mezispotřebu odvětví, veřejnou spotřebu, investice a zahraniční odběr. Výrobci se snaží doplnit zásoby na cílové pokrytí, které se liší podle zboží.
3. **Dostupné vstupy.** Do nabídky zahrň počáteční zásoby, potvrzené příjmy dodávek a výrobu z již dostupných vstupů. Rozděl omezené vstupy mezi konkurenční odběratele podle pravidel trhu, smluv nebo přídělů. Při shodné prioritě rozděl množství poměrně. Nikdy nepřiděl tutéž zásobu dvěma odvětvím.
4. **Skutečná výroba.** Pro každou činnost spočti maximum v jednotkách výstupu jako minimum z plánu, fyzické kapacity, dostupné práce krát produktivita a podílů „dostupný vstup / spotřeba vstupu na jednotku“. Použij pouze nezbytné vstupy s kladným koeficientem. Zaúčtuj skutečně spotřebované množství. Nepoužité vstupy uvolni nebo ponech ve skladu.
5. **Rozdělení hotové produkce.** Dodrž uskutečněné obchody, přepravní omezení a prioritu základní spotřeby. Vykaž splněnou poptávku, chybějící objem, odložené objednávky, ztráty a závěrečné zásoby. Odloženou objednávku příště nevykazuj zároveň jako novou. Nevyužitou službu nebo neuložitelnou elektřinu nelze automaticky převést do dalšího měsíce.
6. **Vypořádání.** Spočti tržby, mezispotřebu, přidanou hodnotu, mzdy, zisk, skutečné daně, úroky, veřejné výdaje a financování schodku. Protistrany zaúčtuj se stejným ID toku. U přeshraniční dodávky zaznamenej převod vlastnictví jednou, zboží ve fyzické přepravě veď odděleně.
7. **Reakce pro příští období.** Aktualizuj nabídky cen, mzdové požadavky, plán náboru, úvěrové podmínky a investice. Publikuj výsledky a podklady pro vládu. Uzavřený měsíc se kvůli nové sazbě nebo pozdějšímu rozhodnutí již nepřepočte.

U jednoduchých výrobních řetězců vyhodnoť základní vstupy před navazující výrobou. U cyklických závislostí vycházej z počátečních zásob a potvrzených dodávek. Pro první verzi můžeš v takovém cyklu zpřístupnit nový mezivýrobek až následující měsíc. Při inicializaci doplň odpovídající provozní zásoby a vysvětli toto zjednodušení. Nulový stav na obou stranách cyklu nesmí vytvořit výrobu z pouhých objednávek.

#### 4.2.3 Suroviny, kapitál a investice

- Rozlož základní poptávku domácností po energii během roku podle klimatického pásma a polokoule. Měsíční rozložení zachovává původní roční objem poptávky. Údržbu veřejných zařízení financuj podle priorit vlády a rozpočtu. Její čerpání ovlivní dostupnou kapacitu zařízení, školy ji použijí při příjmu žáků.

- Postupně rozliš ropu, plyn, uhlí, elektřinu, železnou rudu, měď, další strategické nerosty, hnojiva, stroje a elektroniku. U nerostů eviduj dostupné zásoby v zemi, těžební kapacitu, aktuální těžbu a již vytěžené skladové zásoby. Objev ložiska rozšíří potenciál. Těžbu umožní až investice s časovým odstupem.
- **Kapitál na konci období** = počáteční kapitál + dokončené investice − opotřebení − mimořádné škody. Rozpracovanou výstavbu veď jako investiční tok a oddělený objem nedokončených kapacit. Její pozdější uvedení do provozu nezvyšuje HDP podruhé. Údržba může zpomalit opotřebení.
- Investice reagují na využití kapacit, poptávku, úvěrové náklady, dostupnost kapitálu, stabilitu pravidel, vzdělání a dovoz technologií. Sleduj souhrnnou hodnotu podle měsíce dokončení. Zahraniční kapitál může zvýšit produkci, část budoucích výnosů ale odchází zahraničním vlastníkům.
- U vývozců surovin ukaž, jaká část vývozu a státních příjmů závisí na jedné komoditě. Cenový růst může pomoci rozpočtu a současně zdražit vstupy domácímu průmyslu. Při propadu cen lze použít dříve skutečně vytvořené rezervy.

#### 4.2.4 Ceny, nedostatek a hospodářské režimy

Pro každé zboží odděl cenu výrobce, cenu dovozu po přepravě, clu a přepočtu měny a konečnou cenu včetně neodpočitatelných daní. Při výběru dodavatele zohledni také spolehlivost, závazky, dostupnost a dobu změny partnera. Výrobní náklady počítej ze skutečné mezispotřeby, práce a dalších nákladů. Při nulové produkci použij poslední doložený odhad nákladů a přiznej nejistotu.

**První pravidlo pro volnou cenu** · Přepočítej odchylku nabídky od poptávky jako `napětí = (poptávka − nabídka) / max(poptávka, nabídka)`. Jsou-li obě nula, napětí je nulové. Zkus návrh `změna ceny = clamp(0,20 × napětí + 0,30 × změna jednotkových nákladů, −0,15, +0,15)`. Obě změny jsou desetinné poměry. Nová cena platí pro další období. Váhy i hranice jsou laditelné pro běžné podmínky. Mimořádný krizový režim musí být explicitní, aby limit nezakrýval měnovou krizi. Totéž zdražení nevkládej současně do vstupní ceny a jako další samostatný postih.

| Pravidla ekonomiky | Jak se přiděluje nedostatkové zboží | Co uživatel uvidí |
|---|---|---|
| Převážně tržní | Ceny, smlouvy a výdajové možnosti odběratelů ovlivní objednávky. | Změna ceny, objemu nákupů, ziskovosti a výroby. |
| Regulované ceny | Při závazném stropu vyhodnoť dostupný objem, příděly a případnou dotaci. Rozpočet hradí pouze dotované prodané množství. | Nízká úřední cena může současně doprovázet vysoký nedostatek. |
| Plánované hospodářství | Plán stanoví priority a přidělení zdrojů. Výrobu stále limitují reálné kapacity. | Plnění plánu, dostupnost, neuspokojené potřeby a přebytky. |
| Smíšené či bezstátní uspořádání | Nastav způsob koordinace a financování po odvětvích podle skutečných pravidel. U nepeněžní směny sleduj objemy a krytí potřeb. | Vedle peněžních ukazatelů ukaž fyzickou spotřebu, dostupnost a dobrovolné či veřejné financování. |

**Inflace a kupní síla.** Vytvoř regionální spotřební koš s váhami pro potraviny, energie, bydlení, dopravu, ostatní zboží a služby. Pro základní období nastav index 100. Použij vážené cenové poměry se součtem vah 1. Při změně vah navaž novou řadu přes společné období. Meziroční inflace je `100 × (CPI tohoto měsíce / CPI před 12 měsíci − 1)`. Chybí-li srovnatelné období, ukaž nedostupnost. U zboží bez nabídky nezapisuj nulovou cenu. Samostatně sleduj neuspokojenou část základní spotřeby, aby stabilní ceny nezakrývaly propad dostupnosti.

#### 4.2.5 Práce, mzdy a životní úroveň

- Rozliš počet obyvatel v produktivním věku, ekonomicky aktivní, zaměstnané, nezaměstnané a volná pracovní místa. Sečti údaje za místo bydliště a při regionálním rozboru odliš pracoviště. Zaměstnanost je omezena dostupnou pracovní silou, požadovanou kvalifikací a dopravní dostupností.
- Při krátkém propadu poptávky se může nejprve snížit využití kapacity a odpracovaná doba. Při déle trvajícím poklesu ubývají místa. V oživení roste nejdříve obsazenost a teprve poté kapacita. Rychlost náboru a propouštění nastav za odvětví. Přesun práce mezi odvětvími omez dostupností kvalifikace a délkou rekvalifikace.
- Nominální mzdy reagují postupně na produktivitu, nedostatek pracovníků, cenová očekávání a pravidla odměňování. Reálnou mzdu počítej pomocí cenového indexu. Vyšší mzda podporuje poptávku a současně zvyšuje náklady některých odvětví.
- Disponibilní příjem obyvatelstva tvoří mzdy, ostatní vyplacené příjmy a transfery po odečtení přímých daní a odvodů. Spotřebu omez dostupným příjmem, čerpáním úspor a schváleným čistým financováním. Veď objem úspor a dluhu souhrnně. Nákup na úvěr nesmí zvýšit vykázaný příjem.
- Domácí spotřeba se nejprve snaží pokrýt základní potřeby. Při růstu nejistoty může vzrůst požadovaný podíl úspor a klesnout poptávka po odložitelném zboží. Podíl výdajů na základní potřeby, náklady na bydlení a dostupnost služeb se promítnou do spokojenosti. Nerovnost vyjadřuj pouze doloženým souhrnným indexem.

#### 4.2.6 HDP a kontrola skutečného růstu

Základem je **hrubá přidaná hodnota odvětví = hodnota produkce − mezispotřeba**. Pro HDP v tržních cenách sečti přidanou hodnotu v základních cenách a přičti daně z produktů po odečtení dotací na produkty. Mzdy jsou součástí rozdělení přidané hodnoty. Při jejím výpočtu se znovu neodečítají. Veřejné netržní služby oceňuj v první verzi nákladově. Vyluč vnitřní převody mezi složkami správy.

- **Nezávislá kontrola.** Spočti HDP také jako konečnou spotřebu obyvatelstva a veřejných institucí + hrubou tvorbu kapitálu včetně změny zásob + vývoz − dovoz. Veřejnou investici započti mezi investice, sociální transfer až prostřednictvím skutečné spotřeby. Přecenění starých zásob samo o sobě není vyrobené množství. Nevysvětlený rozdíl obou metod vykaž a dohledávej, nikdy jej nerozpouštěj do náhodné položky.
- **Nominální a reálný HDP.** Nominální hodnoty oceňuj běžnými cenami. Pro první verzi reálného HDP použij pevné ceny společného základního roku na produkci i vstupy. Deflátor HDP a index spotřebitelských cen zobraz zvlášť. Pro mezinárodní mapu drž stálý srovnávací převod a uváděj cenový rok. Změnu tržního kurzu nesmí uživatel zaměnit za skutečný růst produktu.
- **Regiony a státy.** Přiřazuj přidanou hodnotu podle místa výroby. Celostátní čisté daně z produktů rozděl podle doloženého základu nebo označeného odhadu. Pokud rozdělení nelze podložit, zobraz za region hrubou přidanou hodnotu a zřetelně ji odliš od HDP. Vnitrostátní obchod se při konsolidaci vyruší. Změna hranic musí mít samostatný příspěvek k rozdílu mezi dvěma obdobími.
- **Výsledky a revize.** Ukaž uzavřené hodnoty a jejich potvrzené revize. V grafu ukaž změnu proti stejnému období loni, u odvětví příspěvky k růstu a u růstu na obyvatele také vliv změny populace. Pro odvětví bez srovnatelného základu nevytvářej nekonečná procenta.

#### 4.2.7 Daně, rozpočet a veřejný dluh

U států s kalibrací zaúčtuj starobní důchody každý měsíc jako mandatorní část transferů a jako příjem domácností. O jejich výplatu sniž výnosy dostupné pro plánování údržby a výstavby. Přednost mají doložené souhrny výdajů a odhad příjemců.

| Příjem | Základ v modelu | Co mění výsledný výběr |
|---|---|---|
| Daň z příjmů obyvatel a odvody | Souhrn zdanitelných příjmů a mezd | Zaměstnanost, efektivní sazba, zákonné úlevy a úspěšnost výběru. Pro progresivní daň použij kalibrovanou efektivní sazbu z agregátů. |
| DPH a spotřební daně | Způsobilá konečná spotřeba bez daně, případně fyzický objem | Sazba, výjimky a uskutečněná spotřeba. Vstupy s nárokem na odpočet nezdaňuj znovu. |
| Daň ze zisku | Kladný zdanitelný zisk odvětví po uznatelných úpravách | Náklady, mzdy, odpisy, úroky a omezená možnost uplatnění předchozích ztrát. |
| Cla, těžební poplatky a dividendy | Celní hodnota, skutečná těžba nebo vyplacený podíl zisku | Obchodní dohody, vlastnictví, objem, ceny a výpadky dovozu či vývozu. |

U proporcionální daně odděl **předpis = základ × sazba** a **inkaso = předpis × podíl skutečně vybraný v období**. Zbytek rozděl mezi evidované pohledávky a nedobytnou část. Pokud již vstupní efektivní sazba zahrnuje nevybrané daně, nepoužívej tentýž koeficient podruhé. Změna sazeb působí od data účinnosti. Základ reaguje na změny poptávky, vykázaných příjmů, práce a investic podle pravidel níže.

1. Schválený rozpočet rozliš na služby, transfery, infrastrukturu, správu, obranu, výzkum, mimořádné položky a úroky. Odděl plán, závazky, skutečné čerpání a nedoplatky. V recesi mohou klesat příjmy a podle platných pravidel růst sociální výdaje i bez nového zákona.
2. Zobraz primární saldo bez úrokových toků a celkové saldo včetně čistých úroků. Dluh je stav k datu. U poměru dluhu k HDP použij posledních dvanáct uzavřených měsíců nominálního HDP ve stejné měně. Při neúplných datech označ použitou náhradu.
3. Konečný dluh = počáteční dluh + čerpané půjčky − splátky jistiny + kurzové přecenění − odepsaná jistina, případné další úpravy uveď zvlášť. Splátka jistiny je financování. Roční úrokovou sazbu převeď na odpovídající část období. U dluhu s pevnou sazbou přeceň pouze obnovenou a novou část. Vliv oslabení měny počítej jen pro cizoměnovou složku.
4. Při nekrytém schodku rozhoduje vláda mezi použitím hotovosti, dluhem, výdajovými změnami, daněmi, mezinárodním programem a restrukturalizací. Je-li úvěr nedostupný, eviduj odložené platby nebo omez dosud nezávazné výdaje. Rozpočtové rezervy státu a devizové rezervy centrální banky mají samostatná pravidla.
5. Od M8 veď zásahy hráče jako oddělené mimořádné položky podle oddílu 10.4. V grafu ukaž vykázané saldo i saldo očištěné o přímé zásahy. Úprava rozpočtu může být využita na služby, splacení závazků nebo rezervu podle rozhodnutí vlády.

##### Lafferova křivka a skutečná reakce na změnu daní

**Povinné od M1.** Výše vybrané daně vzniká souběhem sazby, velikosti zdanitelného základu a úspěšnosti výběru. Po změně sazby přepočti příjmy při nezměněném chování i po reakci ekonomiky. Vláda smí dojít k závěru, že zvýšením sazby vybere více, méně nebo přibližně stejně. Výsledek se může v čase obrátit. Nepředepisuj všem zemím vrchol při stejné sazbě ani povinný pokles inkasa při vysokém zdanění.

**Výpočet.** Pro každý druh daně a stát veď sazbu, zdanitelný základ, účinnost výběru, pravidla úlev a zpoždění. U práce a zisku rozliš sazbu ovlivňující rozhodnutí o další jednotce příjmu od průměrné sazby, která rozhoduje o předpisu. Při progresi používej souhrnnou efektivní sazbu a odhad mezního zatížení, bez modelování jednotlivých poplatníků. Uvedené rovnice pracují s desetinnými poměry.

1. V kontrolním scénáři nech sazbu beze změny. Ve srovnávacím použij stejný vstupní stav, výchozí rozpočet, poptávku ze zahraničí a vnější šoky. Změň vybranou sazbu. Při srovnání v delším čase sleduj i následné rozhodování vlády a dopady financování.
2. Spočti statický odhad `R_stat = t_nová × B_kontrola × c_kontrola`. Skutečné inkaso běžného období bude `R = t_nová × B_skutečný × c_skutečné`. Při rozkladu změny vůči kontrolní větvi použij postupně rozdíl sazeb při původním základu a výběru, dále novou sazbu krát rozdíl základů krát původní účinnost výběru a nakonec novou sazbu krát nový základ krát změnu účinnosti výběru. Dodatečné inkaso starých pohledávek vykazuj zvlášť. U progresivní daně použij pro inkaso průměrnou sazbu odvozenou pro daný scénář.
3. Pro první izolovanou simulaci proporcionální daně z příjmu použij `B_cíl = B_ref × ((1 − t) / (1 − t_ref))^ε`. Parametr ε vyjadřuje pružnost přiznaného základu vůči podílu příjmu, který po dani zůstane. Vyšší ε znamená silnější reakci. Podmínky jsou `0 ≤ t_ref < 1`, `0 ≤ t < 1` a `ε ≥ 0`. Sazbu na hranici úplného odebrání příjmu vyhodnoť samostatným scénářovým pravidlem. Referenční sazba 100 % by vedla k dělení nulou. U nové sazby 100 % a nulové pružnosti by vznikl neurčitý výraz 0^0.
4. Při stálém základu kontrolní větve přibližuj každý měsíc předchozí základ k cíli o podíl λ z rozdílu. Pro ukázku použij λ = 0,10. V živém světě s proměnlivou produkcí přizpůsobuj obdobně **poměr** k aktuální srovnávací základně. Ukotvi jej vůči pevné kalibraci, po každém měsíci znovu nenásob celý základ stejným šokem. Při vrácení sazby odstraňuj pouze zbývající vliv původní změny. Po užití nové referenční sazby zachovej dosažený stav bez skoku.
5. Jakmile jsou práce, investice, migrace nebo přiznávání příjmů počítány přímo, použij z ε pouze doloženou zbývající reakci. Pokud nelze oddělit překryv, nastav zbytkovou elasticitu na nulu a měř výslednou křivku přes běžné moduly. Pokles zdanitelného základu kvůli přesunu vykázaných zisků nesnižuje automaticky fyzickou výrobu. Stejná nepřiznaná částka nesmí znovu snížit úspěšnost výběru.

| Druh daně | Z čeho se utváří křivka | Co se může projevit později |
|---|---|---|
| Práce a odvody | Čistý výdělek při další práci, odpracovaný objem, účast na trhu práce, přiznaná část mezd a náklady zaměstnavatele. | Změna pracovních míst, přesun aktivity mezi státy, migrace a změna spotřeby. |
| Zisk odvětví | Zisk po nákladech, výnos investice po dani, uplatnitelné ztráty a přesuny přiznaného zisku. | Rozdílná tvorba kapitálu, zavádění technologií a budoucí produktivita. |
| DPH | Cena včetně daně, přenos do cen, změna koupeného množství, osvobození a přeshraniční nákupy. Při ceně bez daně p a sazbě t je konečná cena při plném přenosu p × (1 + t). | Náhrada zboží, změna objemu spotřeby a cestovního ruchu. Pro DPH nepoužívej rovnici čistého pracovního příjmu. |
| Spotřební daň a clo | Sazbu na jednotku násob skutečným objemem, procentní sazbu násob příslušnou hodnotou. | Levnější náhrady, jiný původ zboží, omezení dovozu či reakce partnera. |

**Co vidí hráč.** Karta **Daně** ukazuje platnou sazbu a skutečné inkaso za uzavřená období. Po účinné změně sazby lze ve stejných uzavřených obdobích vysvětlit vliv sazby a měnícího se daňového základu. Rozliš hodnotu za vybraný měsíc a součet od účinnosti. Při porovnání nominálních částek přes více let nabídni i stálé ceny. Vedle inkasa dané daně zobraz potvrzené celkové příjmy, saldo, reálný HDP, zaměstnanost a příjem obyvatel.

**Interní porovnání sazeb.** Ověř Lafferovu křivku a citlivost na kalibraci oddělenými kontrolními běhy ze stejného snímku. Zachovej srovnatelné vnější podmínky a podle potřeby ověř horizont 1, 12 a 36 měsíců. Výsledky patří do kontrol simulace a kalibrace. Výpočty běží mimo živý svět a zachovávají jeho stav.

#### 4.2.8 Měna, úvěry a bankovní krize

##### Vlastní měna a měnová politika každé země

**Závazné pravidlo.** Každý stát mimo měnovou unii má ve výchozím herním režimu vlastní měnu, právě jednu vlastní měnovou autoritu a její samostatná rozhodnutí. Členové jedné měnové unie sdílejí jednu měnu a jedinou měnovou politiku. Každý stát si vede vlastní rozpočet, dluh, výběr daní, bankovní bilanci a regionální ekonomiku. Celní unie, společný trh, pevné navázání kurzu ani členství v politické organizaci samy nespojují měnovou politiku. Při zániku státu a skutečném přechodu k nepeněžnímu uspořádání platí oddíl 4.1.

- **Historická věrnost a herní pravidlo.** Ulož odděleně dobové údaje a skutečné nastavení běhu. U země, která v roce 2000 používala cizí měnu bez formální měnové unie, podle zadání vytvoř vlastní scénářovou měnu a autoritu. Zachovej informaci o historické praxi, nepoužívej vymyšlený kód jako oficiální ISO a rozdíl viditelně označ při výběru světa i v detailu. Výchozí kurz scénářové měny může být navázán na původní platidlo. Nezakládej takové zemi fiktivní členství v unii.
- **Záznam měny.** Stabilní ID, název, kód, menší jednotka, období platnosti, předchůdce, pravidla přepočtu a časová řada kurzů. Všechny částky nesou měnu a období. Region používá měnovou oblast svého státu. Rozpočet, mzdy, ceny a tuzemské úvěry vedou domácí hodnoty. U zahraničních závazků zachovej i měnu původní smlouvy.
- **Kurz.** Pro každou aktivní měnu eviduj kladnou hodnotu q v jednotkách místní měny za jednu společnou referenční jednotku. Částka z A v měně B je `částka_A × q_B / q_A`. Referenční jednotka slouží výhradně přepočtu. Vzájemný kurz dvou členů stejné měny je jedna. Kurzový rozdíl zachyť odděleně od uskutečněného obchodu. Mapu reálného růstu nadále počítej ve stálých cenách.
- **Nastavení autority.** Veď mandát, míru nezávislosti, důvěryhodnost, cíl inflace nebo kurzový cíl, referenční sazbu, případné kurzové pásmo, dostupné rezervy, otevřenost kapitálových toků, poslední rozhodnutí a termín dalšího jednání. Státy se liší prioritami, dostupností údajů, zpožděním a ochotou měnit sazbu. Vláda ovlivňuje pravidla jen v rozsahu platných pravomocí.

| Měnové uspořádání | Kdo rozhoduje | Hospodářské omezení |
|---|---|---|
| Plovoucí kurz | Vlastní autorita země | Sazba reaguje na očekávanou inflaci a aktivitu. Kurz reaguje na obchod, financování a důvěru. |
| Řízený kurz nebo pásmo | Vlastní autorita země | Zvažuje vedle domácí ekonomiky i kurz, zásahy na devizovém trhu a skutečně dostupné rezervy. |
| Pevný kurz | Vlastní autorita země s kurzovým závazkem | Při volném pohybu kapitálu má omezenou volnost sazeb. Rozpor mezi sazbami, kurzem a kapitálovými toky se projeví tlakem na rezervy a rozhodnutím o další politice. |
| Měnová unie | Jedna společná autorita | Přijímá jediné rozhodnutí pro celou oblast. Místní inflace, rozpočtové saldo, bankovní rizika a sazby pro klienty se mohou lišit. |

**Měsíční rozhodnutí.** Nejdříve uzavři statistiky a načti pouze údaje dostupné ke dni zasedání. V unii odvoď inflaci ze společného spotřebního koše s výdajovými vahami a mezeru výstupu z úhrnu reálného a potenciálního produktu ve srovnatelných cenách. Jedno zasedání nesmí být spuštěno znovu pro každého člena. Rozhodnutí začne působit od zveřejněného data. Nové úvěry reagují dříve než staré pevné závazky.

Pro autoritu cílující inflaci lze jako výchozí vodítko použít upravené Taylorovo pravidlo. Počítej v procentech a procentních bodech. `i_cíl = r_neutrální + očekávaná inflace + a × (očekávaná inflace − cíl inflace) + b × mezera výstupu`. Mezera je `100 × (reálný HDP / potenciální HDP − 1)`. Odhad potenciálu vycházející z práce, kapitálu a produktivity ulož s datem. Při chybějícím odhadu nepředstírej přesnost. Přibližuj sazbu k cíli po částech podle nastavené setrvačnosti a omezení dané autority. U pevného kurzu posuď přednostně udržitelnost závazku. Jde o herní pravidlo pro určité mandáty, nepopisuje rozhodování každé skutečné centrální banky.

**Změna měnové oblasti.** Při vstupu do unie, vystoupení, rozpadu nebo přejmenování měny ulož datum, převodní poměr a přesný rozsah přepočtu. V jedné změně převeď domácí ceny, mzdy, vklady, hotovost, daně, závazky a pohledávky podléhající změně. Cizoměnové smlouvy zachovej v původní měně, pokud dohoda nestanoví jinak. Zajisti návaznost cenových indexů, zachovej historické nominální řady a nabídni srovnatelný přepočet. Pouhá výměna jednotky nevytváří inflaci, HDP ani bohatství. Po vstupu ukonči samostatné rozhodování, při výstupu vytvoř účinnou národní autoritu od stejného data. Událost musí být obnovitelná ze snímku.

**Karta Měna.** Ukaž banku nebo jinou měnovou autoritu, měnový režim, členy oblasti, cílovou a aktuální inflaci, sazbu, reálné náklady financování, kurz k vybrané měně, krytí dovozu rezervami, důvod posledního rozhodnutí a vývoj cen dovozu. U člena unie porovnej inflaci země a celé oblasti. Údaje o společných rezervách při součtech neduplikuj.

##### Úvěry a bankovní sektor

Pro M5 stačí jeden souhrnný bankovní sektor na stát a jeden záznam měnové politiky na měnovou oblast. Eviduj stav úvěrů, vkladů, likvidity, vlastního kapitálu, nesplácených pohledávek a ostatního financování. Měsíčně kontroluj rovnost aktiv a součtu závazků s vlastním kapitálem. Nový úvěr, jeho splátka, úroky a odpis pohledávky jsou čtyři odlišné toky.

- Centrální banka reaguje na cíl stanovený jejím mandátem, dostupnou inflaci, aktivitu a případný kurzový závazek. Úvěrová sazba zohlední základní sazbu, rizikovou přirážku a stav bank. Rozhodnutí působí se zpožděním přes nové úvěry, refinancování, investice a poptávku. U měnové unie mají členové stejnou měnovou sazbu, ale mohou mít různé úvěrové náklady.
- Při dlouhém poklesu příjmů roste riziko nesplácení. Ztráty oslabují kapitál sektoru, což může snížit dostupnost úvěrů i pro životaschopná odvětví. Sleduj rozdíl mezi dočasným nedostatkem likvidity a ztrátou kapitálu. Případná veřejná rekapitalizace vyžaduje skutečný zdroj financování a účetní protihodnotu.
- Hospodářské oživení mohou brzdit vysoký dluh, chybějící pracovníci a nedokončené investice. Růst obnovuj podle zlepšených objednávek, nákladů a úvěrových podmínek. Nepřiděluj plošný automatický růst HDP po skončení krize.

#### 4.2.9 Mezinárodní obchod, měnový kurz a závislost

Veď obchodní bilanci zboží a služeb. Pro běžný účet přičti čisté prvotní důchody, například úroky a zisky ze zahraničí, a čisté běžné transfery včetně agregovaných peněz zasílaných ze zahraničí. Dlouhodobý deficit musí mít zdroj financování. Ukládej čisté finanční toky, využití devizových rezerv a případnou nesrovnalost. U každého toku popiš znaménkovou konvenci. Jednu rezervní transakci nezapočítej též do ostatního financování.

Pracuj s kurzem v jednotkách domácí měny za jednotku referenční měny. Vyšší hodnota znamená oslabení domácí měny. U plovoucího kurzu vyhodnoť tlak z obchodu, kapitálových toků, úrokového rozdílu a důvěry s omezenou měsíční odezvou. U pevného kurzu sleduj použitelnou rezervu, náklady podpory a možnost změny režimu. Při ztrátě důvěry se vláda může rozhodnout pro jednání o pomoci, rozpočtové změny nebo úpravu kurzu. Výsledek není předurčen.

**Přenos šoků.** Při omezení dodávek zobraz podíl postiženého partnera, zásoby ve dnech běžné spotřeby, náhradní kapacitu a čas potřebný k náhradě. Podporuj obchodní odklon k jiným zemím, výjimky ze sankcí a dražší dovoz. Šok jedné komodity může vývozci zlepšit rozpočet a odběrateli zároveň snížit kupní sílu. Výnosy a náklady odvozuj z potvrzených toků. Při konsolidaci světa porovnej vývoz a dovoz ve stejném ocenění, období a měně. Dopravní služby, cla a zaokrouhlení vysvětli zvlášť.

##### Námořní a letecká přeprava v mezinárodním obchodě

Na existující obchodní vazbě mezi územími rozliš **námořní, leteckou, pozemní a případně říční přepravu**. Zboží může využít více navazujících druhů dopravy. Přepravní kapacitu, zpoždění a cenu vyhodnocuj souhrnně za region a významnou vazbu. Jednotlivé lodě a letadla na mapě nemusí mít databázové záznamy.

1. **Nabídka přepravy.** U každé aktivní vazby a dostupného druhu dopravy eviduj zbývající kapacitu za období, obvyklou cenu, dobu přepravy, spolehlivost a již zpožděný objem. Kapacitu přístavů a letišť sdílejí všechny civilní vazby regionu. Vojenský symbol sám o sobě nezvyšuje kapacitu pro civilní obchod.
2. **Volba způsobu dopravy.** Ověř dostupnost obou konců a potřebné návaznosti. Při porovnání nabídek zohledni cenu v cíli, časovou citlivost zboží, riziko zpoždění a dosud volnou kapacitu. Část objemu lze přesunout jinam, jen pokud je k dispozici skutečná náhradní přeprava. Zboží bez přepravy zůstává u zdroje nebo jako nevyřízená poptávka podle sjednaného stavu.
3. **Společný objem.** Ulož za období a komoditu jeden souhrnný obchod mezi vývozcem a dovozcem, k němu rozdělení objemu mezi alternativní spojení. U návazné trasy může být stejná tuna zaznamenána ve výkonu lodní i pozemní dopravy. Ve vývozu, dovozu a přírůstku zásob se objeví jednou. Platby za dopravu účtuj jako službu podle poskytujícího území. U pouhého tranzitu nepřipisuj přístavní zemi plnou hodnotu zboží.
4. **Omezení provozu.** Události z katalogu o zpoždění námořní přepravy a přetížení odbavení využij přímo. Při omezení letištní kapacity postupuj podle stejných pravidel dostupnosti. Odděl nově odeslaný objem, náklad na cestě a skutečně přijatý objem. Přesměrování ani navrácení kapacity nesmí zvýšit sklad před skutečným přijetím.
5. **Zobrazení toku.** Loď nebo letadlo zobraz jen pro existující obchodní spojení s potvrzeným pohybem v daném období nebo se zbožím na cestě. Rozjednané dohody bez přepravy mohou být vidět jako přerušované plánované vazby bez pohybujících se značek. U zastavené přepravy zobraz důvod a zadržený objem. Pokud je k dispozici jen měsíční součet, popiš animaci jako přehled za měsíc a neodvozuj z ní přesný čas příjezdu.

#### 4.2.10 Ekonomické zákonitosti a jejich role v simulaci

**Priorita ekonomického jádra.** Každá níže uvedená vazba musí mít konkrétní vstup, výstup, zpoždění a test. Účetní identity kontroluj přesně. Ekonomické modely používej pro rozhodování a reakce na podmínky. Empirické vztahy ověřuj na delších řadách. V dokumentaci parametrů uveď zdroj, výchozí období, jednotky, rozsah citlivosti a případný herní odhad. Koeficient z jedné země nepřebírej mechanicky na celý svět.

| Princip | Pravidlo pro agenta | Jak ověřit výsledek |
|---|---|---|
| Nabídka, poptávka a cenová elasticita | Při ostatních nezměněných podmínkách uprav požadované množství podle poměru nové a původní reálné ceny umocněného na zápornou absolutní hodnotu elasticity. Při nulové ceně použij pravidla dostupnosti. Omez výdajovou možností, substitucí a nabídkou. | Dvě komodity s různou citlivostí zareagují na stejný cenový šok rozdílně. Po odeznění šoku se nesmí každý měsíc opakovat celý původní procentní pokles. |
| Daňové břemeno a Lafferova křivka | Rozliš zákonného plátce a nositele ekonomického nákladu. Změnu nepřímé daně děl mezi cenu pro zákazníka a marži podle reakce nabídky a poptávky. Úplné promítnutí do ceny je pouze jeden scénář. | Při méně pružné poptávce a pružné nabídce ponese větší část spotřebitel. Ověř změnu objemu nákupů, základu i konečného inkasa. |
| Náklady obětované příležitosti a komparativní výhoda | Omezenou práci, kapitál a dopravní kapacitu rozděluj mezi odvětví. Porovnej, kolik jiné produkce stojí dodatečná jednotka. U obchodu zohledni clo, čas, cenu dopravy i riziko výpadku. | Země může dovážet výrobek, i když ho sama vyrábí efektivněji, protože jiná činnost jí přináší větší relativní výhodu. |
| Klesající mezní produkt kapitálu | Při stejné práci a technologii použij pro odhad potenciálu např. `Y* = A × K^α × L^(1−α)`, kde 0 < α < 1, K je využitelný kapitál, L práce upravená o kvalifikaci a A použitá produktivita. Normalizuj na výchozí hodnoty. | Druhá stejně velká investice přidá méně potenciálního produktu než první. Tento odhad nahrazuje odpovídající kapacitní limit. Znovu jím nenásob skutečnou výrobu. |
| Okunův zákon | Ověřuj vztah změny míry nezaměstnanosti vůči rozdílu mezi růstem skutečného a potenciálního produktu. Připusť zpoždění a rozdíly v odpracované době, účasti i produktivitě. | Při delší recesi prověř růst nezaměstnanosti. Když zaměstnanost již vychází z odvětví, nepřičítej další ztráty míst podle regrese. |
| Phillipsova křivka s očekáváními | Napjatý trh práce a očekávaná inflace ovlivňují příští mzdová vyjednávání. Nabídkové šoky působí přes náklady výroby a dovozu. | Cenový šok energie může současně zvýšit inflaci i nezaměstnanost. Kontrolní vztah nesmí podruhé navyšovat vypočtené CPI. |
| Fisherův vztah | Pro interní rozhodování odvoď očekávanou reálnou sazbu jako `(1 + nominální sazba) / (1 + očekávaná inflace) − 1`. Použij srovnatelnou splatnost a desetinné podíly. Hráči ukaž zpětný výpočet se skutečnou inflací. | Vyšší nominální sazba při ještě rychleji rostoucích očekávaných cenách nemusí znamenat přísnější podmínky. |
| Taylorovo pravidlo a měnové trilema | Uplatni rozhodování autority z oddílu 4.2.8. Plná volnost sazeb, zcela pevný kurz a neomezené kapitálové toky nemohou dlouhodobě fungovat současně bez přizpůsobení. | Při tlaku na pevný kurz ukaž, jak se změnily rezervy, sazba, průchodnost kapitálových toků nebo kurzový režim. |
| Fiskální multiplikátor a vytěsnění | Sleduj, kolik dodatečné poptávky pokryje domácí výroba, kolik dovoz a kolik se přenese do cen. Reakce úvěrů, rezerv a sazeb může omezit soukromé investice. | Porovnej stejnou veřejnou zakázku v ekonomice s volnou kapacitou a v ekonomice na hranici možností. Multiplikátor měř jako výsledek porovnání, nepřidávej jej k HDP zvlášť. |
| Automatické stabilizátory | Při poklesu zdanitelných příjmů se mění inkaso a podle pravidel podpory také transfery. Zohledni výdajové limity a dostupné financování. | Při neměnných sazbách může v recesi vzrůst schodek a čisté příjmy obyvatel mohou klesnout méně než hrubé mzdy. |

U každé změny odděl přímý dopad, navazující reakce a účetní kontrolu. Například po zvýšení DPH nejprve rozděl dopad mezi cenu a marži, pak vyhodnoť nakoupený objem a skutečné inkaso. Z něj odvoď saldo. Lafferova křivka zobrazuje výsledek tohoto řetězce. Žádný další koeficient s názvem „Laffer“ nesmí nakonec znovu krátit příjmy.

#### 4.2.11 Technologický růst bez seznamu vynálezů

Technologie se vyvíjejí souvisle po celou simulaci. Sleduj výrobní postupy a účinnost využívání znalostí souhrnně za odvětví. Nepotřebuješ pojmenované vynálezy, pevný strom výzkumu ani předem dané datum objevu.

| Veličina | Rozsah | Jak se mění |
|---|---|---|
| Světová technologická hranice F | Jedno kladné číslo za odvětví odvozené z výzkumu napříč zeměmi | Ročně podle výsledků dříve financovaného výzkumu, kvalifikace a spolupráce. Výchozí hranice může být 100, pozdější růst nemá umělý strop 100. |
| Dostupné znalosti Z | Stát a odvětví | Porostou díky vlastnímu výzkumu, mezinárodní spolupráci, vzdělání, obchodu a přílivu kapitálu. Izolace může zpomalit další přenos. |
| Skutečně používaná úroveň A | Region a odvětví | Závisí na dokončených investicích, kvalifikaci, infrastruktuře a financování. Pokud oblast nemá vlastní data, použij označený odhad či státní úroveň. |
| Technologický odstup | Odvozená hodnota | Ukaž zvlášť absolutní vývoj A a relativní poměr A/F. Region může zvyšovat produktivitu a zároveň zaostávat za rychleji rostoucí světovou hranicí. |

1. Odděl výdaje na výzkum od jeho opožděného výsledku. Použij skutečně čerpané prostředky ve stálých cenách, podíl kvalifikované práce a klesající přírůstek přínosu dalších peněz. Zpoždění ukládej jako souhrny podle termínu dokončení. Rovnoměrný růst všech států o pevné procento není součástí modelu.
2. Po vyhodnocení vlastních výsledků aktualizuj světovou hranici a dostupné znalosti. V jednoduchém modelu je nová hranice maximum dosavadní hranice a nově dosažených úrovní znalostí jednotlivých zemí v odvětví. Sdílení zpřístupní během období pouze část existující mezery. Jedna země svým zavedením již známého postupu nevytvoří druhý světový průlom. Omez šíření téže změny v jednom kroku přes řetězec zemí.
3. Měsíčně použij například `A_nové = A + rychlost_zavedení × max(0, Z − A)`. Rychlost je podíl 0–1 z dosud nevyužité mezery za měsíc. Omez ji skutečným financováním, dovednostmi a infrastrukturou. Po přerušení dovozu nemaž již osvojené znalosti. Poškozenou kapacitu vykaž samostatně.
4. Změnu A promítni podle odvětví do produktivity práce, vstupní náročnosti, ztrát při přepravě nebo dostupnosti služeb. Přínosy rozděl podle zvolené kalibrace. Stejnou úsporu nezapočítej současně plně do kapacity, cen i přidané hodnoty. Růst produktivity může při omezené poptávce nejprve snížit potřebný objem práce a zvýšit poptávku po rekvalifikaci.
5. Stávající událost `research_breakthrough` otevře možnost dodatečného růstu znalostí v příslušném odvětví, `university_grant` přidá financování podle dohody. Ani jedna sama nezvýší výstup všech regionů. Růst probíhá i bez mimořádných událostí.

**Zobrazení.** V detailu ukaž výdaje na výzkum v poměru k HDP, technologický odstup, tempo zavádění, změnu produktivity a nejsilnější omezení. Mapu přepínej podle odvětví. Pro období bez srovnatelných měření přiznej modelový odhad a jeho nejistotu.

#### 4.2.12 Domácí a mezinárodní cestovní ruch

Počítej měsíční toky z významných výchozích států do cílových regionů, domácí návštěvy a zbytkovou skupinu méně významných vazeb. Při agregaci zachovej stát původu pro zahraniční účet. Každá vazba vede počet cest, přenocování, průměrnou dobu pobytu a útratu. Jednodenní návštěvy sleduj odděleně. Turista se nezapočítává do migrace, trvalé populace ani pracovní síly cíle.

1. **Vznik poptávky.** Ze souhrnných disponibilních příjmů, nákladů, kalendáře a ochoty cestovat odvoď rozpočet na cesty. O tento objem sniž dostupný rozpočet ostatní spotřeby. Zachovej možnost necestovat, utratit méně nebo zvolit domácí cestu. Roční sezonní váhy rozlož do měsíců se součtem 1 a u různých regionů použij odlišné vrcholy sezony.
2. **Výběr cíle.** Zohledni atraktivitu krajiny a kultury, klima, dostupnost dopravy, vízová omezení, pověst, bezpečí, kvalitu služeb, přeplnění a cenu pobytu v měně návštěvníka. Při kurzech definovaných v oddílu 4.2.8 stojí místní koš v měně původu `cena_v_cíli × q_původu / q_cíle`. Přičti cestu tam a zpět. Oslabení měny může přilákat návštěvníky, ale zdražení místních služeb může výhodu vyrušit.
3. **Kapacitní omezení.** Počet uskutečněných cest omez zbývající osobní přepravou, dostupností služeb a ubytováním. Lůžkonoci = použitelná lůžka × provozní dny. Nocujícím přiděl pouze dostupné lůžkonoci. Jednodenní návštěvníci nezaberou lůžko. Sdílené kapacity rozděl mezi všechny země původu současně. Neuspokojená poptávka může přejít do jiné oblasti, jiného měsíce nebo zaniknout. Běžný provoz eviduj i bez události `tourism_boom`, která pouze zvýší poptávku v dané sezoně.
4. **Účtování.** Rozděl útratu za ubytování, stravování, místní dopravu, nákupy a další služby. Zahraniční návštěvník vytváří příjem z cestovního ruchu v cíli a odpovídající výdaj v zemi původu. Vnější účty vyrovnej stejným ID a kurzem. Mezinárodní jízdné zachyť podle skutečného poskytovatele dopravy odděleně. Domácí cesta přesměruje spotřebu mezi regiony, není vývozem. Tržby, přidanou hodnotu a daňový výnos zobraz samostatně. Turistická útrata je část již vykázaných prodejů, nesmí se znovu přičíst k HDP.
5. **Dlouhodobý vliv.** Sezonní zaměstnanost, tržby, investice, tlak na bydlení a vodu i přetížení dopravy závisí na reálném využití kapacit. Zobrazená spokojenost může reagovat kladně na pracovní příležitosti a záporně na zhoršení dostupnosti služeb. Povodeň, politická krize nebo dlouhá omezení spojení mohou snížit návštěvnost a zpomalit obnovu pověsti i po opravě škod.

**Mapa a detail.** Přidej vrstvy „Přenocování na obyvatele“, „Obsazenost“, „Příjmy ze zahraniční turistiky na obyvatele“, „Závislost na cestovním ruchu“ a směrové toky návštěvníků. Závislost počítej jako podíl přímo připsatelné přidané hodnoty cestovního ruchu na celkové přidané hodnotě daného území. Na kartě regionu ukaž kalendář sezony, nejčastější země původu a dopad uzavření spojení. Přepravu osob odliš od nákladu ikonou, legendou a vlastními jednotkami. Počet cestujících nelze odvodit z počtu zobrazených letadel.

#### 4.2.13 Ekonomika v detailu státu a regionu

V záložce **Hospodářství** zobraz na první obrazovce reálný růst na obyvatele, inflaci, nezaměstnanost, vývoj kupní síly a největší aktuální omezení výroby. U státu přidej saldo, dluh, financování, měnu a hlavní obchodní partnery. U regionu přidej skladbu odvětví, zaměstnanost, průměrnou mzdu, kapacity a dostupnost nezbytných statků. Pro každý graf uveď jednotku, období a stav dat.

- **Proč se změnil HDP?** Rozlož změnu podle odvětví a ukaž hlavní příčiny, například omezení energie, změnu vývozu a uvedení investice do provozu.
- **Proč zdražilo bydlení nebo zboží?** Rozliš náklady vstupů, kurz, daně, změnu poptávky a nedostatek. U vzájemně závislých vlivů uveď společný nebo nevysvětlený příspěvek. Nesčítej dvakrát stejné dopady.
- **Kam jdou peníze?** Ukaž plán a čerpání, běžné a mimořádné položky, náklady obsluhy dluhu a návaznost výdajů na skutečně poskytované služby.
- **Koho zasáhl problém v zahraničí?** Z detailu suroviny zvýrazni příslušné partnery a regiony, které mají omezenou výrobu. Rozliš potvrzený výpadek a výpadek, který v uzavřeném období pokryly zásoby.

**Životní úroveň** · Za region sleduj příjem na obyvatele po daních a transferech, cenový index, dostupnost bydlení a podíl výdajů na základní potřeby. Při růstu nominálního příjmu o 5 % a cen o 10 % se reálná kupní síla změní o `1,05 / 1,10 − 1 ≈ −4,55 %`. Nerovnost lze vyjádřit jedním souhrnným indexem, pokud je k dispozici. Ze samotného průměru ji nelze určit.

**Spokojenost** · Pro první verzi převeď kupní sílu, zaměstnanost, bydlení, služby a bezpečí na stupnici 0–100 s pevně popsanými mezemi. Zkus váhy 30, 25, 15, 15 a 15 %. Měsíčně přibliž skóre o čtvrtinu rozdílu k cíli. Při chybějící složce uveď rozsah pokrytí a přepočti váhy dostupných složek. Bez dat nezobrazuj skóre. Podporu vlády ovlivní také důvěra, politické postoje a připsání odpovědnosti. Rozlišuj životní podmínky a ochotu volit vládní stranu. Všechny váhy jsou návrhy ke kalibraci.

### 4.3 Diplomacie, armády a území

#### Armáda jako instituce státu

| Oblast | Souhrnný model | Důsledky |
|---|---|---|
| Lidé | Počet aktivních, záloh, nástupů a odchodů, režim služby, délka závazků a personální kapacita | Přechod do aktivní služby ubírá příslušný objem civilní pracovní síly. Záloha se s civilní prací může překrývat. Populace zůstává stejná. |
| Rozpočet | Schválené a skutečné výdaje, mzdová a provozní část, podíl na HDP, personální připravenost a dlouhodobá udržitelnost | Rozšíření potřebuje peníze i čas. Schodek a nedostatek pracovníků omezují další růst. |
| Politika | Civilní kontrola, legitimita, důvěra, závislost kabinetu na armádě, pravomoc jmenovat vedení a schvalovat mandát | Při ústavní krizi zvaž setrvání vlády, vyjednaný přechod, vojenskou správu nebo obnovu civilní kontroly. |
| Společnost | Souhrnné ztráty, vysídlení, výdaje na veterány, návrat do civilní práce, dopad na služby a důvěru | Změna zdravotních a sociálních výdajů, pracovní síly, migrace a veřejné podpory může přetrvat i po dohodě. |

Vyhodnocuj konflikt na strategické úrovni států a celých regionů. Sleduj politické cíle, zdroje, mezinárodní podporu, délku, intenzitu, hospodářskou zátěž a ochotu jednat. Výsledky mohou zahrnovat pat, dohodu, změnu správy a dlouhodobý spor. Jednotky a operace popisuj ve státních a regionálních souhrnech. Výzbroj eviduj podle typu, počtu kusů a tech power na škále 0 až 100. Tech power porovnávej v rámci stejného typu.

#### Složení ozbrojených sil a jejich zobrazení

V záložce **Armáda** ukaž vedle celkového počtu osob oddělené přehledy následujících složek. Zahrň personální a rozpočtové důsledky, politické závazky a změny v čase. Každá kategorie má vlastní význam a jednotku. Nesčítej počet osob, lodí a letadel do jediného skóre.

| Složka | Co evidovat souhrnně | Viditelný dopad ve hře |
|---|---|---|
| Pozemní síly a pěchota | Celkový počet osob v pozemních silách, z toho pěchota, odděleně zálohy. U dostupných regionálních údajů eviduj podíly přítomnosti. | Změna počtu osob souvisí s civilní pracovní silou, mzdovými výdaji a regionální přítomností. Na mapě ji vyjadřuje pozemní značka s vlajkou a počtem. |
| Loďstvo | Personál námořnictva, souhrnný rozsah hladinového loďstva, podíl na rozpočtu a přítomnost vojenských přístavů. | Karta státu ukáže velikost a dlouhodobou finanční zátěž loďstva. Na mapě se objeví souhrnná námořní značka odlišná od obchodních lodí. |
| Ponorky | Samostatná podkategorie námořnictva se stavem dostupnosti údajů, souhrnným počtem ve scénáři, pokud je doložený, a podílem již zahrnutých nákladů. | V přehledu loďstva ukaž samostatný řádek a vývoj v čase. Na mapě přidej symbol ke státnímu souhrnu loďstva. Nezobrazuj domnělou polohu plavidel. |
| Letectvo a vojenská letadla | Personál, počet vojenských letadel v souhrnu za stát, rozpočtový podíl a regionální přítomnost letectva. | Vojenská značka s vlajkou nad regionem a odkazy na letiště scénáře. Změna výdajů a počtu osob se promítne do účtů státu. |
| Strategické síly a mezikontinentální střely | Za stát eviduj veřejný status, jistotu podkladu, platnou politiku, pohotovost a výdaje zahrnuté v obraně. Hlavice eviduj v celých kusech podle regionů. | V přehledu státu ukaž zásoby, vazbu na smlouvy a diplomatické reakce. U potvrzeného incidentu rozliš způsob použití a výsledek obrany. Status nedává přímý bonus armádě. Mapa zachycuje celostátní stav, při přiblížení také zásoby a škody v regionech. |

**Účetní pravidla.** Pozemní síly, námořnictvo, letectvo, případná samostatná strategická složka a ostatní společné služby se při vykazování personálu a výdajů vzájemně vylučují. Pěchota je část pozemních sil a ponorková složka je část námořnictva. Pokud jsou strategické výdaje již zahrnuté v jiné složce, uveď je jako „z toho“. Složky mohou být v různých státech uspořádané odlišně. Při importu zachovej mapování zdrojových kategorií a nezařazený zbytek. Odliš doloženou nulu, chybějící údaj a kategorii, kterou konkrétní stát nerozlišuje.

**Vývoj v čase.** Rozpočet schvaluje stát jako celek. Měsíčně rozděl skutečně dostupné peníze mezi složky podle schváleného plánu. Rozliš personální výdaje, provoz a dlouhodobé investice. Ukaž plán, čerpání, podíl na celku a změnu proti minulému roku. Vláda může měnit priority v rámci schváleného rozpočtu. Přesun peněz mezi složkami nesmí navýšit celkový rozpočet ani okamžitě vytvořit novou kapacitu. Politické rozhodnutí, jeho financování a změna evidovaného stavu mají samostatná data. Stávající kreditní bonus k připravenosti uplatni jen jednou za stát.

**Armády na mapě.** Pro každou kombinaci státu, regionu a viditelné složky použij nejvýše jednu souhrnnou značku. Znak státu určuje, komu zobrazené síly patří. Odliš jej od státu spravujícího území. Pokud působí v jednom kraji více států, zobraz rozbalitelný skupinový symbol. V míru může být značka klidná, při zaznamenané změně přítomnosti krátce zvýrazni dotčený kraj a umožni otevřít událost. U potvrzeného přesunu ve hře může klient krátce propojit obě regionální značky animací. Během přechodu započítej přesouvaný souhrn právě jednou. Průběh územního konfliktu přebírej z jeho stávajícího záznamu.

**Míra detailu.** Součet regionální přítomnosti, přítomnosti mimo území státu a nerozděleného zbytku musí odpovídat státnímu počtu aktivních osob. U zahraniční přítomnosti započítej osoby do státu, kterému náleží, a v hostitelském regionu je ukaž zvlášť. Pokud je k dispozici pouze státní údaj, použij státní značku. Vojenské přístavy a letiště zobrazuj jako symbolické body scénáře na úrovni regionu s označením „Přibližné zobrazení“. Nepřiřazuj jim samostatnou ekonomiku ani přesné údaje o poloze skutečných jednotek. U námořních značek použij vhodnou pobřežní kotvu. U území bez pobřeží nevytvářej fiktivní mořský přístav.

**Kontrola bojiště.** Od přiblížení 5 odliš státní hranici od linie kontaktu a vyznač směr přesunu vojsk. Obsazené části bojiště zobraz šrafováním podle strany, která je drží. Pás bez kontroly vykresli zvlášť. Podíly vztáhni k bojišti dané bitvy a při otevření úseku k jeho hloubce. Umožni přiblížit i malý zábor bez zvětšování jeho podílu. Zachovej svrchovanost i historický stav k datu hlášení.

**Jednotky na frontě.** Od úrovně přiblížení 7 lze ve vrstvě bitev rozbalit [rozmístění pozemních útvarů](calibration/front-deployment.md). Značky rozepisují přítomné síly na frontě a nezvyšují regionální ani národní součty. Poloha je schematická a vychází z denního přiřazení k úsekům. Zvlášť ukaž vojáky na linii, účastníky přímého boje, zálohy, podporu a začleňované posily. Při chybějícím rozpisu zachovej souhrn příslušné strany.

#### Jaderné zbraně jako politický faktor

Od M4 zahrň **jaderné odstrašení, spojenecké záruky a politické následky krizí**. Cílem je, aby se státy během sporů rozhodovaly jinak podle vnímaného rizika, smluv a důvěry. Jaderné postavení samo nezvyšuje sílu armády, rychlost postupu ani pravděpodobnost získání území. Vlády rozhodují na úrovni státu. Zásoby a společenské dopady sleduj po regionech.

| Údaj | Kde se eviduje | Jak se projeví |
|---|---|---|
| Veřejně známé jaderné postavení | Stát, datum platnosti, zdroj a míra jistoty | Rozlišuj veřejně deklarované postavení, politiku nejednoznačnosti, stav bez vlastního odstrašení a nedostatek podkladů. Nejistotu zobraz uživateli i při rozhodování ostatních států. |
| Jaderné hlavice | Výchozí odhad za stát, průběžná evidence za region | Zvlášť eviduj dostupné, dočasně zajištěné a zničené kusy. Zbývající zásoba spolu s použitými, vyřazenými a ztracenými kusy musí dát výchozí počet. Veřejný postoj sám počet neurčuje. |
| Smluvní postavení | Stát a časově platná dohoda | Eviduj účast na Smlouvě o nešíření jaderných zbraní (NPT), závazky k odzbrojení, mezinárodní ujednání a případné politické spory o jejich plnění. Smluvní kategorii odliš od veřejně uváděného stavu. Civilní jaderná energetika je samostatný ekonomický údaj. |
| Bezpečnostní záruka | Směrovaná vazba poskytovatele a příjemce | Sleduj existenci výslovného závazku, důvěru v něj, dobu platnosti a konzultace. Členství v alianci samo neurčuje obsah záruky. Příjemce nezískává vlastní jaderné postavení. |
| Vnímané riziko eskalace | Vztah dvou států a konkrétní krize | Ukaž stupně běžné, zvýšené, vážné a kritické napětí. Hodnocení obou stran může být odlišné. Samostatně ulož příčiny změny a důvěru v dostupné informace. |
| Politické a rozpočtové náklady | Stát | Sleduj celkový související veřejný výdaj, mezinárodní tlak, podporu dohody a obavy veřejnosti. Pokud je částka zahrnuta v obraně, zobraz ji jako její součást. Nevytvářej druhý výdaj. |

**Rozhodování při krizi**

1. Při vzniku sporu, změně dohody, zásadní diplomatické zprávě nebo běžné měsíční revizi přehodnoť vnímané důsledky další eskalace. Použij stejnou historii vztahů jako u ostatní diplomacie. Ukaž, co se změnilo proti předchozímu hodnocení.
2. Při věrohodném odstrašení zvyš v hodnocení vlády politickou cenu přímého střetu a relativní přitažlivost konzultací, příměří a zprostředkování. Zvyš také váhu humanitárních následků. Záruka nezajišťuje mír ani automatický vstup spojence do války. Mohou pokračovat obchodní spory, sankce či diplomatická izolace.
3. Přerušení rozhovorů a nejasné závazky mohou prodloužit nejistotu. Umožni mimořádná jednání spojenců, nabídku neutrálního prostředníka, konferenci pod záštitou OSN, dohodu o omezení napětí, odzbrojovací jednání nebo postupnou obnovu důvěry. Platná smlouva se sama nezruší při výměně vlády.
4. Krize může proměnit podporu vlády, zájem o investice, náklady zahraničního financování a ochotu uzavírat dlouhé obchodní smlouvy. Nejprve změň očekávání či rizikovou přirážku. Dopad na HDP a zaměstnanost se dopočítá podle oddílu 4.2. Rozliš dočasnou nervozitu od skutečných ztrát. Po uklidnění se nejistota postupně vrací k běžným hodnotám.
5. Úroveň „kritické“ sama nespouští katastrofu. Pokud alternativní scénář obsahuje jadernou humanitární katastrofu, veď ji jako jeden mimořádný děj se společným ID. Eviduj souhrnný dopad na obyvatelstvo, dostupnost péče, vysídlení, hospodářství, zemědělství, životní prostředí a dlouhodobou obnovu. Rozsah a nejistotu dopadů čerpej z označených scénářových předpokladů. Pozdější zdravotní a ekonomické důsledky účtuj v příslušných obdobích. Hra neposkytuje ovládání zbraní ani možnost vyvolat tento děj za kredity.

6. Ve World 2000 se způsobilá vláda při ztrátě kontroly nad územím rozhoduje samostatně. Vážnost posuzuje podle podílu výchozího obyvatelstva v okupovaných regionech při aktuální svrchovanosti a podle kontinuity státní správy. Použití vyžaduje funkční správu, oprávnění vlády, dostupné hlavice, připravený nosič a nepřerušené kritické jednání. Každou takovou epizodu posuď jednou. Pokračující ohrožení po rozhodnutí zachovat zdrženlivost nezakládá každý den další pokus. Platné příměří a ukončení bojů jednání zastaví.

7. Závazek nepoužít jaderné zbraně jako první snižuje ochotu k prvnímu použití úměrně důvěryhodnosti závazku. Porušení zůstává možné a zhorší důvěru ve stát i jeho záruky. Po změně režimu může vláda závazek potvrdit, přezkoumat nebo odvolat. Během přezkumu zůstává v platnosti. Odliš odvolání závazku, jeho porušení a změnu vlády. Archivní údaje zůstanou vázané na datum rozhodnutí.

8. Odliš neověřenou zprávu, úplné zachycení, částečné zachycení a potvrzený zásah. Odečti všechny použité hlavice včetně zachycených. Jen potvrzený zásah může vyvolat fyzické následky a samostatné rozhodnutí protistrany o odpovědi. Uveď způsob použití, závažnost a souhrnný dosah. Následky zúčtuj v existujících bilancích. Zobrazení odděl od rozhodování vlád. Podrobnosti a hranice modelu uvádí [jaderná politika a munice](calibration/nuclear-policy.md).

9. Rozlišuj střelivo pro ruční zbraně, tankovou, hlavňovou, raketovou a leteckou munici. Sklady a přeprava rezervují stejný národní zůstatek. Zničená zásoba se účtuje jednou vlastníkovi a odděleně od spotřeby.

10. Potvrzený zásah skladu může zničit část hlavic v daném regionu nebo vést k jejich dočasnému zajištění. Poškození skladu samo nevyvolá jadernou explozi. Při ztrátě kontroly nad územím zablokuj přístup ke zbývajícím hlavicím. Změna správy ani vznik nového státu zásoby neduplikuje a nezpřístupní je novému správci. Po návratu regionu vyžaduj před uvolněním hlavic bezpečnostní kontrolu.

11. Při postupu fronty se stát pokusí v mezích přepravy přesunout zásoby do bezpečného skladu. Při potvrzené okupaci odepiš právě jednou zbytek konvenční munice ve skladu. Zvlášť eviduj znehodnocenou část, použitelnou kořist připsanou protivníkovi a opuštěný zbytek. Hlavice, které obránce nestihl přemístit ani znehodnotit, zůstanou zablokované pro obě strany. Na mapě zobraz potvrzené výsledky za posledních sedm dní.

**Vývoj světa.** Změny veřejného postavení, přijetí záruky, ukončení závazku či dohoda o odzbrojení mají datum, aktéry a politickou příčinu. Rozpad státu sám nezkopíruje status na všechny nástupnické státy. Do vyjasnění právního nástupnictví pracuj s nejistotou a samostatnými diplomatickými jednáními. Výzkum civilní energetiky ani běžné zvýšení armádní připravenosti tento status nemění.

**Zobrazení.** V panelu státu otevři kartu „Jaderná politika“ se třemi oddělenými pohledy na veřejné postavení, smlouvy a záruky. Mapa umožní zvýraznit státy zapojené do vybrané dohody, poskytovatele a příjemce záruk a současné diplomatické krize. Detail krize ukáže časovou osu, nabídky jednání, vývoj důvěry, dopad na rozpočet a změnu oproti předchozímu měsíci. Každá simulovaná změna musí být odlišitelná od historického výchozího údaje. V přehledu armády propoj stav hlavic se zásobami podle regionů na mapě. V herních přehledech uváděj hodnoty a data účinnosti. Citace a odkazy na podklady uchovávej v katalogu a dokumentaci.

#### Jak terén ovlivní postup armád

U probíhajícího pozemního konfliktu mezi sousedními regiony odvoď pro každou bitvu souhrnný postup dané strany v rozmezí 0–100 ze společného ukazatele převahy v oddílu 4.3.1. U státu bez regionů použij jeho území. Jde o herní ukazatel průběhu dané fáze. Nevyjadřuje procento obsazené rozlohy. Moře mezi ostrovy samo o sobě nezakládá pozemní sousedství.

- Při aktualizaci konfliktu použij dostupnost mezi dotčenými územími z oddílu 4.4.1. Horské rozhraní, rozsáhlé suché oblasti s nízkou dostupností nebo dočasná záplava mohou postup zpomalit. Zohledni rozdíly mezi jednotlivými vazbami stejného kraje. Samotná přítomnost řeky či hor kdekoli v regionu není důvodem plošně zpomalit všechny jeho vazby.
- Pro první verzi násob pouze kladný základní přírůstek postupu faktorem dostupnosti v rozmezí 0 až 1. Příměří, zastavení nebo ústup vyhodnoť zvlášť. Při změně podmínek přepočti budoucí přírůstky a zachovej již dosažený stav. Na hodnotě 100 uzavři konkrétní bitvu a předej výsledek k posouzení v rámci války. Změna kontroly vyžaduje vlastní zaznamenané rozhodnutí. Uznaná hranice se automaticky neposouvá.
- Vysvětlení u mapy ukáže základní a skutečnou změnu za období, přetrvávající vliv krajiny a dočasné omezení. Přepnutím na fyzickou mapu se zobrazí související krajina. Zachovej úroveň celých regionů bez simulace jednotlivých útvarů, tras nebo přechodů.

#### Válka od vzniku sporu po poválečné uspořádání

U vzdálené intervence sleduj vedle mezistátní války i civilní správu v zasažené zemi. V regionu se podíly vlády, domácí opozice a zahraniční správy sečtou na 100 %. Změna vlády zachová svrchovanost, měnu, dluh a účetní příslušnost regionů. Převaha opozice na mapě znamená podíl na místní správě. Změny hranic nadále vyžadují vlastní územní dohodu.

Životaschopnost vlády vyhodnocuj při měsíční uzávěrce podle kontroly obyvatelstva, fungování správy, loajality, podpory, financování a mezinárodního uznání. Po předání vlády může domácí napětí ustoupit, přerůst v povstání či občanskou válku nebo vést k návratu původního hnutí. Mezinárodní mír sám neukončuje domácí krizi. Výsledky ověřuj samostatně pro obě úrovně včetně obnovy uloženého stavu. [Pravidla a výsledky kontrol](calibration/overseas-politics.md)

Odděl **dlouhodobý spor**, **období ozbrojeného konfliktu** a **účast konkrétní strany**. Jeden spor o samosprávu může přetrvat desetiletí, během nichž nastanou dvě války a několik období klidu. U občanské války mohou regiony podporovat různé politické cíle a některé zůstat mimo konflikt. Připojení zahraničního aktéra nemění automaticky původní předmět sporu.

| Fáze | Co model vyhodnocuje | Možný další vývoj |
|---|---|---|
| Dlouhodobý spor | Územní nároky, způsob vlády, zastoupení regionů, platnost dohod, rozdělení příjmů ze zdrojů. | Pokračující spor, reforma, soudní řešení, zprostředkování. |
| Politická krize | Konkrétní událost, reakce stran, postoje spojenců, domácí omezení a nabídky kompromisu. | Ústupek, dohoda, neúspěšné rozhovory, otevřený konflikt. |
| Otevřená válka | Rozsah zasaženého území, účast jednotlivých stran, změny kontroly, veřejná podpora, hospodářské a lidské následky. | Rozšíření na další regiony, odchod účastníka, patová situace, rozhovory nebo ukončení. |
| Příměří | Signatáři, konkrétní regiony, platnost, závazky, hlášená porušení a důvěra ve vyjednávání. | Prodloužení, částečné porušení, návrat konfliktu, dlouhodobý klid nebo mírová dohoda. |
| Poválečný vývoj | Plnění dohody, bezpečí návratu, bydlení, obnova škol, pracovních míst a správy, majetkové spory. | Stabilizace, trvající rozdělení území nebo nová epizoda původního sporu. |

**Území** · U regionu odděl mezinárodně uznávaný status, nároky, faktickou správu a účetní příslušnost. Při nejasné kontrole může mít celý region stav „sporný“. Změna správy, autonomie, připojení, rozdělení státu i sjednocení pracují výhradně s celými regiony. Drobný spor může ovlivnit vztahy bez překreslení mapy. Obyvatelstvo, zásoby a výroba se při převodu přepíší právě jednou. Předchozí snímky si uchovají původní hranice.

#### 4.3.1 Bitvy v regionech

**Co bude hráč sledovat.** V jedné válce se současně bojuje o Severní kraj a o Údolí. V prvním regionu převaha několikrát přejde z jedné strany na druhou a obě vlády nakonec přijmou dohodu. V Údolí mezitím jedna strana zvítězí. Na mapě má být zřejmé, proč se výsledky liší, kdy se situace obrátila a co se změnilo pro obyvatele. Hráč může kterýkoli den zpětně otevřít, aniž by změnil živý svět.

**Rozsah M4.** Bitva je časově omezený děj uvnitř války, vztažený k jednomu celému regionu nebo nedělenému státu. Může trvat den i několik měsíců. Při změně účetního měsíce pokračuje. Účastníky, rozpočet, obyvatelstvo a dostupnost čti z již existujících souhrnů. Všechny hodnoty a prahy níže jsou výchozí parametry herního modelu. Nevyjadřují empirický odhad výsledku skutečné bitvy.

##### Vznik, účastníci a souběh

1. **Otevření.** Při zahájení války, změně účasti nebo rozšíření sporu na region prověř, zda zde dvě protistrany skutečně mají evidovanou účast, neslučitelné místní cíle a platné rozhodnutí o pokračování konfliktu. Příměří tuto dvojici pozastaví. Samotná přítomnost armády, sousedství nebo územní nárok nestačí. Při splnění podmínek založ bitvu jednou a zaznamenej počáteční správu i důvod otevření. U již probíhajících válek při startu světa umožni otevřít existující epizodu s neznámým datem začátku.
2. **Místní cíl.** Vstupní záznam určí, zda se rozhoduje o zachování správy, změně správy nebo ukončení konfliktu v regionu bez územního nároku. U občanské války používej politické strany konfliktu uvnitř jednoho státu. Vytvoření opozice nezakládá další stát ani nové obyvatelstvo. O cíli vlády, autonomii nebo uznání samostatnosti dále rozhodují politika a diplomacie.
3. **Koalice.** Každá strana může sdružovat více účastníků. Eviduj datum vstupu, odchodu, důvod a skutečně přidělenou účast. Spojenecký slib, diplomatická podpora nebo finanční příspěvek samy nikoho do bitvy nezapojí. Vstup či odchod člena mění budoucí dny. Historické výsledky a názvy účastníků v době události zachovej.
4. **Více střetů.** Pro stejnou válku, region a neuspořádanou dvojici protistran smí běžet jen jedna neuzavřená bitva včetně pozastavené. Více zapojených sousedních regionů nevytvoří kopie téže bitvy. U tří vzájemně nepřátelských stran připusť samostatné dvojice jen tam, kde střet skutečně probíhá. Na mapě je seskup. Součet účasti jednoho aktéra ve všech bitvách omez jeho dostupným regionálním souhrnem a v součtu stavem státu. Všechny požadavky vypořádej společně před výpočtem výsledků.
5. **Nová epizoda.** Obnovení po místním příměří pokračuje ve stejné bitvě. Po uzavření musí přijít nová změna podmínek a nové rozhodnutí. Další bitva má vlastní ID, odkaz na předchozí a nový výchozí stav. Stejný nezměněný spor nesmí každý den automaticky zakládat novou bitvu.

##### Denní průběh

Odliš **stav bitvy**, **aktuální převahu**, **intenzitu dění** a **výsledek**. Prudký střet může několik dní zůstat nerozhodný. Velká dosavadní převaha může přetrvat po celé příměří, přestože se nic nemění.

| Stav | Vstupní podmínka | Co se děje dál |
|---|---|---|
| Probíhá | Obě strany jsou zapojené a místní dohoda průběh nepozastavila. | Vyhodnoť jeden den, změny účasti, vývoj převahy a následky. První den začíná na nule, pokud scénář nedokládá rozběhnutou bitvu. |
| Pat | Po sedm po sobě jdoucích aktivních dní je rozdíl mezi nejvyšší a nejnižší hodnotou převahy nejvýše 4 body. Zahrň i stav před prvním z těchto dnů. | Výpočet pokračuje. Upozorni na rostoucí náklady a otevři možnost jednání. Při překročení rozpětí 4 bodů ve stejném klouzavém okně označ obnovený pohyb. |
| Pozastavena | Vstoupilo v platnost příměří příslušné dvojice v tomto regionu. | Zachovej převahu, nepočítej aktivní den ani nový střet. Přeruš sled pro vyhodnocení patu a obratu. Zdravotní péče, návraty obyvatel a obnova mohou pokračovat. |
| Uzavřena | Dosažen rozhodný výsledek, účinná dohoda, potvrzené ukončení účasti nebo zánik předmětu bitvy. | Ulož konečný stav, důvod, poslední aktivní den a datum uzavření. Další změny správy a obnovy se připojí jako následné události. |

**Pořadí jednoho dne.** Nejprve uplatni účinnou dohodu o ukončení, poté místní příměří a změny účastníků. Při příměří zaznamenej i změny členství. Vyhodnocení pokračování odlož do skončení příměří, pokud dohoda nebo výslovné ukončení účasti bitvu už neuzavřely. Při skončení příměří vyžaduj potvrzení, že obě strany pokračují. Bez něj zůstane bitva pozastavená s důvodem „čeká se na rozhodnutí“. Pouhé hlášení o porušení příměří vyvolá politické posouzení. Až potvrzená změna jeho platnosti umožní další aktivní den.

**Zvláštní případy.** U vnitřního konfliktu rozliš správu regionu a podporu jeho obyvatel. Vítězství jedné strany automaticky nepřepíše volební preference. U události s námořním nebo leteckým kontextem, která se týká dostupnosti civilního obchodu, eviduj dočasné omezení u příslušného státu nebo regionu a odkaz na zasažené obchodní vazby. V detailu ukaž vývoj dostupnosti dopravy, zpoždění a výpadek příjmů. Takový výsledek sám nezakládá nárok na území ani pozemní sousedství. Není-li možné určit jeden dotčený region, událost zůstává v přehledu války na úrovni státu. Z kontextu nevytvářej samostatnou mapu mořských nebo vzdušných sektorů.

**Sdílení účasti.** Pokud požadavky na účast přesahují dostupný souhrn, zkrať je ve stejném poměru. Počty osob zaokrouhli dolů, zbývající osoby rozděl podle největších desetinných zbytků a při shodě podle stálého ID. U chybějících údajů použij přiznaný scénářový odhad. Doložená nula má jiný význam. Bez příspěvku jedné strany zastav výpočet a ověř odchod nebo změnu mandátu. Ztráta dat ani dočasný nedostatek přidělené kapacity neznamenají vítězství protivníka.

##### Jak vznikne denní změna

Použij dvě stálá označení A a B po celou dobu bitvy. Ulož jedinou veličinu `S` od −100 do +100. Kladná hodnota značí dosavadní převahu A, záporná převahu B. V detailu vyjádři postup A jako `max(S, 0)` a postup B jako `max(−S, 0)`. Při obratu nejprve ubývá dosavadní náskok a potom vzniká převaha druhé strany. Graf se zobrazuje v bodech. Z hodnoty nelze odvodit rozlohu, počet obyvatel pod správou ani pravděpodobnost vítězství.

| Denní vstup | Význam v první verzi | Odkud pochází |
|---|---|---|
| P · podíl účasti | 100 × účast strany / součet účasti obou stran | Použij srovnatelné přidělené počty po vypořádání souběhů. Historický souhrn celé armády sem nevkládej. |
| R · připravenost | 0–100 | Převezmi účinnou hodnotu státu se zpožděním již určeným modulem armády. Rozpočet ani případný kreditní bonus nepřičítej znovu. |
| M · morálka | 0–100 | Výchozí údaj scénáře, dále pozvolná změna podle důvěry ve vedení a stability účasti. Veřejná podpora války je zvláštní ukazatel. |
| U · vyčerpání | 0–100 | Nese se v čase za účastníka a region. Krátké přerušení ani přejmenování bitvy jej nevynuluje. |

Pro koalici váž R, M a U jednotlivých účastníků jejich vypořádaným podílem. Příspěvky P obou stran dávají dohromady 100. Samotný počet členů koalice nepřidává body. Při hře bez údajů o morálce použij označený výchozí odhad 50. U nového konfliktu může vyčerpání začínat na nule, u probíhajícího scénář určí odhad.

1. **Skóre dne.** Pro každou stranu spočti `V = 0,40 × P + 0,30 × R + 0,20 × M + 0,10 × (100 − U)`. Rozdíl je `D = V_A − V_B`. Váhy jsou verzované společně se scénářem. Vysvětlení pracuje se čtyřmi příspěvky k rozdílu, takže lze přímo ukázat, co se od včerejška změnilo.
2. **Kolísání.** V běžné hře přidej k D jeden společný los ξ z hodnot −2, 0, +2 s pravděpodobnostmi 20 %, 60 %, 20 %. Jeden los pro celou dvojici zachová symetrii. Ulož jej s výsledkem dne. V testu lze dosadit nulu. Neprováděj los pro uzavřenou nebo pozastavenou bitvu. Vnější událost již zahrnutou ve vstupu nikdy nepřičítej jako další náhodný bonus.
3. **Základní pohyb.** Při absolutní hodnotě `D + ξ` nejvýše 4 je změna nulová. Jinak použij `b = clamp((D + ξ) / 4, −10, +10)`. Znaménko určí stranu, které tento den přibývají body. Pokud jeden den převládá opačný směr než dosavadní náskok, jde nejprve o zmenšení náskoku.
4. **Dostupnost.** Pro dotčenou meziregionální vazbu použij předchozí pravidlo terénu jednou, pro stranu, která získává body. Při více platných vazbách spočti průměr vážený příslušnou účastí. U čistě vnitroregionálního děje bez takové vazby použij neutrální faktor 1. Nepřidávej druhou srážku za tutéž krajinu. `S_nové = clamp(S + b × dostupnost, −100, +100)`. Při záporném b jde o kladný přírůstek ve směru B. Politicky dohodnutý odchod účastníka se tímto vzorcem neřídí.
5. **Přesnost a důvody.** Zaokrouhli výsledné S na setiny bodu, při přesné polovině od nuly. V zápisu použij celé setiny. Ukaž skutečnou změnu po omezení na krajní hodnoty. Při S = 98 a návrhu +6 je změna +2. Přebytek se nepřenáší do dalšího regionu ani bitvy.
6. **Obrat.** Denní změna směru, vyrovnání na nule a výměna vedoucí strany jsou tři různé děje. Po dosažení alespoň 5 bodů na jedné straně po dva souvislé aktivní dny potvrď její převahu. První potvrzení je vznik vedení. Teprve stejné potvrzení opačné strany vyvolá zprávu o obratu. Příměří vynuluje rozpracovanou dvoudenní řadu, uchová však poslední potvrzenou stranu. Rozhodný výsledek má přednost před zprávou o obratu.
7. **Důsledky pro další den.** Intenzitu zadej jako klid, nízkou, střední nebo vysokou. Při vzniku aktivní bitvy je výchozí střední. Pravidelný přezkum stran a události ji mohou pro příští den změnit. Při příměří je nulová. V první kalibraci za nízkou, střední a vysokou intenzitu přidej 0,5, 1 nebo 2 body vyčerpání denně, při celodenním klidu odečti 1. U společného souhrnu více bitev važ přírůstky podílem účasti a aktualizuj jej jednou. Jednou za sedm dní posuň M o desetinu rozdílu k průměru důvěry ve vedení a stability účasti. Stabilita je procento posledních sedmi dní s platným mandátem a splněnými závazky vůči účastníkům. Řádné příměří samo tuto hodnotu nesnižuje. Všechny indexy drž v rozsahu 0–100. Vliv uzávěrky se projeví od dalšího dne.

**Změna intenzity.** Každá vláda při týdenním přezkumu vybere pro příští období pokračování ve stávajícím rozsahu, omezení účasti, rozšíření mandátu nebo návrh na přerušení. Využij rozhodování z oddílu 4.5. Porovnej náklady se schváleným rozpočtem, podporu mandátu, únavu a přijatelnost nabídky druhé strany. U koalice zohledni jen skutečně schválené změny a zapiš společný postoj, pokud vznikl. Pro první herní verzi sniž intenzitu o jeden stupeň, pokud obě strany schválily omezení, a zvyš ji nejvýše o jeden stupeň, pokud je schválené rozšíření a druhá strana současně neomezuje účast. V ostatních případech ji ponech. Stupně aktivní bitvy jsou nízká až vysoká. Návrh příměří sám nezastaví průběh. Účinná dohoda má přednost a po potvrzeném obnovení vrať naposledy schválený aktivní stupeň, pokud mezitím rozhodnutí neurčilo nový. U odlišných vstupů umožni stejný posun převahy při rozdílném zatížení obyvatel a rozpočtu.

**Vyhodnocování patu.** Při nulové dostupnosti stále rozliš aktivní střet bez postupu a právně platný klid. Při chybějícím potvrzení účasti přepni do pozastavení, označ důvod a vyžádej přezkum. Každých sedm kalendářních dní a po významné změně vlády, členství či stavu bitvy projdi možné politické reakce. I při nulové změně S mohou vznikat náklady. Dlouhý pat zvyšuje politickou váhu dohody a mediace. Počet dní sám nevyrobí vítěze.

##### Jak bitva skončí a koho výsledek zavazuje

| Důvod uzavření | Výsledek v kronice | Co může následovat |
|---|---|---|
| S dosáhne +100 nebo −100 | Místní vítězství A nebo B | Vyhodnoť původní cíl. Při úspěšném zachování správy ponech správce. U jiného cíle předej požadavek na samostatné rozhodnutí. |
| Jedna strana výslovně ukončí účast | Odchod strany, případně dosažení cíle protistrany | Ověř, zda zůstali další členové koalice a zda se skutečně naplnil místní cíl. Změna člena sama neukončuje bitvu. |
| Platná dohoda ukončí střet | Dohoda s uvedenými podmínkami | Respektuj datum a územní rozsah. I při vysokém náskoku může dohoda ponechat dosavadní správu. |
| Obě strany odejdou, cíl zanikne nebo válka skončí bez místního rozhodnutí | Bez rozhodnutí s uvedeným důvodem | Zachovej poslední doložený stav správy a otevřené otázky předej politickému řešení. |

**Rozhodnutí o území.** Po každém dni shromáždi výsledky všech bitev vztahujících se k témuž regionu. Nejprve zohledni platnou územní dohodu v rozsahu, který zavazuje dotčené strany. Bez ní posuď, zda jediná strana skutečně převzala správu, má trvající mandát a existuje potvrzený záznam o převzetí. Při protichůdných výsledcích označ kontrolu za spornou a zachovej účetní příslušnost do rozhodnutí. Nikdy nerozhoduje pořadí zpracování bitev. Zapiš nejvýše jednu účinnou změnu správy regionu za den. Zvlášť eviduj uznání hranic a odpovědnost za účetní převod. Místní vítězství samo neukončuje celou válku.

**Dopad na vlády.** Při přezkumu načti skutečné výdaje vůči schváleným, délku, stav služeb, dosavadní ztráty, plnění místních cílů, důvěru veřejnosti a nabídky jednání. Každá vláda hodnotí stejný výsledek podle svého původního cíle. Může přijmout kompromis, požádat o prostředníka, ponechat dosavadní mandát nebo ho ukončit. Uveď hlavní důvod a cenu zvolené možnosti. Vítězná vláda může po nákladné bitvě přijít o podporu. Prohra v jednom kraji sama nezpůsobí pád režimu. Válku ukonči podle dohody nebo ukončení účasti ve válce, nikoli pouhým sečtením vítězství.

##### Následky, které přežijí poslední den bitvy

- **Lidé a péče.** Odděl souhrnné údaje o zemřelých, nově zraněných, návratech do služby či civilního života, nově vysídlených a navrátivších se. Stav osob čekajících na péči přenášej do dalších dní. Odhady mohou mít interval a datum zpřesnění. Neznámý počet nesmí vyplnit nula. U opravy záznamu promítni pouze rozdíl, odděl datum děje od data zveřejnění. Zemřelé z řad armády započti do demografie podle příslušnosti právě jednou. U přesunu obyvatel propoj výchozí i cílovou oblast.
- **Rozsah následků.** Pro umělý scénář používej verzované souhrnné předpoklady podle intenzity a délky. U historických údajů zachovej uvedenou nejistotu. Skóre S neurčuje lidské ztráty ani rozsah škod. Pokud se v regionu překrývá více bitev, vytvoř pro sdílené civilní následky jeden regionální souhrn za den. V první verzi pro společnou zátěž převezmi nejvyšší aktivní stupeň a eviduj všechny zdrojové bitvy. Přímo doložené různé události lze připojit samostatně. Součet nových dopadů omez dosud dostupným stavem.
- **Hospodářství.** Rozliš schválené výdaje, skutečné čerpání, výpadek výroby a trvalou ztrátu kapitálu. Dočasné omezení sníží dostupnou kapacitu služeb, dopravy, ubytování a výroby po dobu platnosti. Po skončení se uvolní pouze dočasná část. Trvalé škody vyžadují práci, financování a čas. HDP, výběr daní a kurz reagují v původních modulech. Ve výsledku vysvětli, proč se mohou daňové příjmy zhoršovat i po uzavření bitvy.
- **Jedna příčina, více pohledů.** Souhrn bitvy odkazuje na příslušné dopady přes jejich ID. Při sčítání za válku sluč společné záznamy. Rozděl škody během střetu a následné náklady obnovy. Při výročí nebo po 30 a 90 dnech nabídni srovnání s posledním dnem před bitvou. Pokud mezitím v kraji došlo k povodni nebo jiné krizi, odděl doložený příspěvek od změny, kterou nelze spolehlivě přisoudit jedné příčině.

##### Mapa, karta bitvy a kronika

1. **Světová mapa.** Vrstva „Bitvy“ seskupí probíhající střety podle území. Při přiblížení se objeví značka u názvu kraje, počet souběžných bitev a symbol pro probíhající střet, pat či příměří. Použij tvar i text. Výplň kraje se nadále řídí zvolenou tematickou vrstvou. Spornou správu vyznač šrafováním. Při překryvu nabídni výběr armády, regionu nebo bitvy.
2. **První obrazovka.** Název, vlajky a jména stran, válka, správce, stav, kalendářní a aktivní dny, poslední změna a jeden řádek vysvětlení. Například „Severní kraj · 12. den. Dnes získala převahu Lydie. Náskok Arvenie zanikl včera. Správa kraje se nezměnila.“ Ukazatel vystřeď na nule a drž stálé pořadí stran. Kliknutí na jméno otevře stát, návrat zachová datum i výběr.
3. **Proč se výsledek změnil.** Na grafu zobraz průběh S, přerušení, vstup a odchod člena, dočasné omezení, vyrovnání, potvrzený obrat a uzavření. Rozbalovací výpočet ukáže včerejší stav, složky rozdílu, los, vliv dostupnosti, zaokrouhlení a skutečnou změnu. Přidej přepínač „Dopady na obyvatele“ a odkaz na veřejné finance. Vedle grafu nabídni tutéž historii v tabulce.
4. **Zprávy.** Zveřejni začátek, potvrzený obrat, vznik patu, dohodu, její ukončení a konečný výsledek. Drobné změny sdruž. Na vysoké rychlosti zachovej všechny milníky v historii i tehdy, když celá bitva proběhla mezi dvěma zprávami klientovi. Volitelné zastavení u důležité zprávy v místní hře platí až po potvrzení dne. Ve sdíleném světě zastaví jen přehrávání vlastního pohledu.
5. **Kronika.** Uzavřený záznam zachová cíle a členství k tehdejšímu datu, největší převahu každé strany, zvraty, dny příměří, důvod ukončení a přehled následků. Umožni porovnat dvě bitvy jedné války a otevřít stav mapy před událostí a po ní. Novější opravy označ. Zpětné přehrání nezakládá další události ani pokyny.
6. **Detail fronty.** Na čísle úseku porovnej hodiny kontaktu, přítomné útvary obou stran, opevnění a kontrolu území. Útvar může působit ve více úsecích. Jeho detail ukazuje počty v jednotlivých úsecích, připravenost, únavu a provozuschopnou pozemní techniku. Při přehrávání historie ber linii i jednotky vždy ze stejného denního hlášení a stejné větve. Při chybějícím hlášení ukaž mezeru. Změna měřítka, přehrávání ani výběr jednotky nemění stav simulace.

#### Mezinárodní společenství

U mezinárodních organizací eviduj orgány, členství, rozpočet, pravomoci a jednací řád platný k danému datu. Každý stát může současně patřit k několika organizacím. Podporuj kandidaturu, přijetí, pozastavení práv, vystoupení, vznik nového bloku i zánik organizace. U změny členství vypořádej závazky a rozpracované regionální a státní investice.

| Instituce | Chování v první verzi modelu |
|---|---|
| Valné shromáždění OSN | Jeden hlas na člena. Běžné otázky řeší většina přítomných a hlasujících, důležité otázky dvě třetiny. Zdržení se do tohoto základu nepočítá. Politické doporučení ovlivní diplomacii, samo nepřepíše zákony států. |
| Rada bezpečnosti OSN | Pro rok 2000 eviduj 15 míst, z toho 5 stálých. Procedurální rozhodnutí vyžaduje 9 hlasů pro. U věcných otázek navíc nesmí hlasovat proti žádný stálý člen. Zdržení se stálého člena není veto. Zohledni povinné zdržení se strany sporu v příslušných případech podle čl. 27 Charty OSN. |
| NATO | Společná rozhodnutí vznikají konsensem po konzultacích. Odliš žádost o konzultaci, společné stanovisko a konkrétní příspěvky spojenců. U kolektivní obrany posuzuj závazky podle čl. 5 a samostatné rozhodnutí každého člena o podobě pomoci. |
| Evropská unie | Rozliš přístupová jednání, členství, jednotný trh, zemědělskou politiku, společný rozpočet a měnovou unii. Pravidla rozhodování vybírej podle oblasti a dobové smlouvy. Kandidát nezíská všechny výhody člena. |
| WTO | Obchodní spor projde stížností, konzultacemi, případným posouzením a plněním výsledku. Sleduj délku sporu, změny obchodních podmínek a náklady pro obě ekonomiky. |
| MMF a Světová banka | Odděl finanční program při problémech s financováním od dlouhodobého projektu obnovy. U MMF pracuj s dobovou hlasovací silou. Rozliš půjčku, grant, jednotlivé tranše, podmínky čerpání a budoucí splátky. |
| Humanitární organizace a dárci | Modeluj odhad potřeb, dostupné peníze, souhlas s pomocí, místní kapacitu a podíl obyvatel, ke kterým se pomoc dostala. Potravinová pomoc doplňuje zásoby. Peněžní pomoc zvyšuje kupní sílu tam, kde lze zboží koupit. |

**Průběh rozhodnutí** · Zapiš předkladatele, verzi návrhu, jeho cenu, právní účinek, termín, hlasovací pravidlo a zdroj prostředků. Členové reagují podle vlastního zájmu, předchozích slibů, veřejného mínění, společných hodnot a nákladů. Mohou vyjednat změnu, návrh odložit, hlasovat či zablokovat konsensus. U každé země zobraz odůvodnění, případný odlišný veřejný postoj a později skutečné jednání.

**Mezinárodní reakce** · Umožni nabídku prostředníka, konferenci dárců, společná hospodářská opatření, pozorovatelskou misi nebo fond obnovy. U každého opatření eviduj účel, rozsah, výjimky pro humanitární pomoc, datum přezkumu a podmínky ukončení. Odděl přijetí rozhodnutí, národní provedení, financování a skutečný dopad. Neúspěch jedné rezoluce nevylučuje bilaterální pomoc. U mírové mise sleduj mandát, souhlas hlavních stran, nestrannost, financování a termín vyhodnocení.

#### Vztahy mezi jednotlivými zeměmi

Pro každou významnou dvojici udržuj **dva směry vztahu** a společnou historii. Země A může být na B existenčně závislá, zatímco B má několik snadno dostupných alternativ. Zároveň mohou intenzivně obchodovat a vést politický spor. Jeden ukazatel přátelství by tento rozdíl skryl.

| Rozměr | Jak jej určit | Co ovlivní |
|---|---|---|
| Diplomatický status | Uznání, zastoupení, omezení kontaktů, přerušení či obnovení vztahů s datem platnosti. | Dostupné kanály jednání, možnost přímého vyjednávání nebo potřebu prostředníka. |
| Důvěra v dodržení závazků | Historie splněných a porušených slibů, jejich význam, náprava a doba od události. | Požadované záruky, ochotu přijmout dlouhou smlouvu nebo poskytnout úvěr. |
| Obchodní a finanční závislost | Podíl partnera na dovozu a vývozu podle komodit, dostupnost náhrad, investice a dluhové vazby. | Cenu přerušení spolupráce, citlivost na recesi partnera a motivaci hledat další trhy. |
| Politická shoda | Shoda po tématech, společná hlasování, priority vlády a mezinárodní závazky. | Podporu návrhů v organizacích, vznik dočasných koalic a výběr partnera pro společný projekt. |
| Spory a vnímané ohrožení | Nevyřešené nároky, platné dohody, předchozí krize a jejich průběh. | Ochotu přijmout prostředníka, vztah ke spojenectvím a naléhavost jednání. |
| Veřejné mínění a mezilidské vazby | Postoje obyvatel a regionů, studium, cestování, migrační toky a zkušenosti s předchozí spoluprací. | Domácí politickou cenu kompromisu, cestovní ruch, migraci a délku podpory zahraniční pomoci. |

**Diplomatická paměť** · U události ulož aktéra, příjemce, téma, sílu dopadu, datum a případný poločas odeznění. Smluvní povinnost trvá do splnění či ukončení podle smlouvy. Krátkodobý dojem postupně slábne. Pro první model počítej dočasný příspěvek jako `počáteční změna × 0,5^(uplynulé měsíce / poločas)`. Pokud A poskytne B slíbenou pomoc a důvěra B v A získá 8 bodů s poločasem 12 měsíců, po roce zbývají 4 body a po dvou letech 2. Důvěra A v B se bez vlastního důvodu nemění. Při výměně vlády přehodnoť cíle kabinetu a zachovej platné smlouvy, obchod i historickou zkušenost.

#### Jednání, plnění a záruky ve Světě 2000

Vláda může vést dvě až čtyři vlastní jednání současně podle kapacity správy. Jedna kopie u žadatele slouží oběma stranám. Návrh určuje předmět, minimální množství, délku a podmínky plnění. Pouze žadatel vidí, jaké údaje o stabilitě, důvěře a spolehlivosti měl při podání první nabídky. Novější hlášení tyto podklady nepřepíšou. Protistrana může navrhnout změnu. Po pěti kolech bez shody jednání skončí. Nový kabinet nebo změna režimu vyvolá přezkum. Původní závazky ani dosavadní nedoplatky tím nezaniknou.

| Předmět | Co se započítá za uzavřený měsíc |
|---|---|
| Energie | Dodávka konkrétního nosiče v TWh. U zkapalněného plynu rozhoduje přijetí nákladu. |
| Jídlo | Jednotky jídla skutečně doručené mezi regiony obou států. |
| Průmyslové dodávky | Hodnota převzatých vstupů v milionech USD. |
| Rozvojová pomoc | Skutečně vyplacená část dvoustranných grantů a úvěrů v milionech USD. |
| Technologická spolupráce | Celé měsíce kontaktu, během nichž obě země financovaly výzkum. |

Plnění začíná po podpisu. Přebytek může vyrovnat starší dluh, budoucí splátky se nepředplácejí. Dohoda nemění přepravní kapacitu, zásoby ani rozpočtový limit. Nouzová doložka dovolí při doložené ztrátě kapacity snížit nejvýše tři splátky. Změna minima po dohodě stran platí až pro další měsíce. Úmyslné vypovězení má delší dopad na důvěru než dočasný výpadek.

Paměť státu uchovává až 64 vztahů a 12 nejsilnějších zkušeností s každým partnerem. Pověst poskytovatele a zkušenosti příjemce ovlivňují vznik koalic i váhu bezpečnostních záruk. Poválečná záruka se uplatní při novém útoku uvedeného protivníka. Hlasování v obranném paktu a odpověď na stejnou záruku se počítají jen jednou. Odchod po ztrátě zákonného mandátu má menší dopad než vědomé opuštění společné obrany.

#### Pohled státu

Zpravodajská služba sleduje sousedy, mocnosti, spojence, obchodní partnery a účastníky krizí. Pro porovnání přepočítá rozpočty do společné měny kurzem platným ke dni hodnocení. Výběr se obnovuje měsíčně a v krizi i mezi uzávěrkami. Každá služba uchovává nejvýše 28 hodnocení. Přímí spojenci mohou předat nové vlastní poznatky. Převzaté hlášení se dál nešíří. Při výrazném rozporu zůstává viditelný i druhý odhad.

Odhady počtu příslušníků armády, bojové připravenosti a hospodářské stability mají společné datum pozorování. Prvních čtrnáct dnů se důvěra stářím nesnižuje. Poté služba ztrácí bod za každé dva dny. Hlášení s nulovou důvěrou nebo stářím alespoň 180 dnů se nepoužije. Rozmezí na mapě vyjadřuje nejistotu odhadu. Pomlčka znamená chybějící údaj, nula je platné pozorování. Chybějící ekonomické údaje samy o sobě nedokládají nedostatek zásob.

Vláda zohledňuje vlastní informace při vyjednávání, posouzení ultimát, výběru dodavatelů a stanovení válečných cílů. Bluf či neodhalené vměšování mohou zkreslit hlášení. Skutečné počty, boj a účetnictví zůstávají oddělené. Neveřejná jednání jsou do odhalení přístupná jen z pohledu účastníků. Zpravodajská mapa načte skutečné hodnoty až při výslovném porovnání. Oba pohledy musí patřit ke stejné větvi, verzi a dni hry. Mapa **Odchylka** zobrazuje rozdíl mezi uloženým odhadem a stavem k vybranému dni. U připravenosti a stability je rozdíl v bodech, u počtu vojáků v procentech skutečného počtu. Při nulovém základu nebo chybějících údajích zůstane pole prázdné. Kladné hodnoty znamenají nadhodnocení. Stáří hlášení je podstatné, část rozdílu mohla vzniknout až po pozorování.

### 4.4 Služby, krajina a dlouhodobý vývoj

Každý řádek pracuje s několika údaji za region nebo stát. Změna rozpočtu se promítá do skutečné kapacity až po uplynutí potřebné doby. Detaily uvedené v názvu události jsou součástí zprávy.

| Oblast | Co uchovávat | Co se přepočte |
|---|---|---|
| Vzdělání | Počet míst a zájemců podle stupně, pedagogické úvazky, dokončování studia, kvalifikace populace | Každý školní rok omez přijaté kapacitou. Z minulých souhrnných nástupů a míry dokončení odvoď budoucí absolventy. Časem ovlivní produktivitu, výzkum a dostupnost kvalifikované práce. |
| Osobní doprava | Dostupnost v regionu a u významných dvojic regionů objem dojížďky, kapacita, cena, průměrná doba a spolehlivost | Omezení spojení zhorší přístup k práci, vzdělání i péči. Dojížďka mění využití služeb a dostupnost práce, bydliště zůstává stejné. |
| Nákladní doprava | Přepravní kapacita, náklady, průměrné zpoždění a objem ve zpoždění za významnou vazbu | Nižší kapacita omezí obchod. Dodávka přesunutá do dalšího měsíce smí zvýšit sklad jen při přijetí. |
| Zdravotnictví | Potřeba péče, financovaná kapacita, personální kapacita, pokrytí a neuspokojená potřeba | Dostupný objem omezí nejnižší kapacita po převodu do stejných jednotek. Sousední region využije jen volnou část. Dlouhodobý nedostatek ovlivní nemocnost, účast na práci a úmrtnost. |
| Bydlení | Bytová kapacita, tempo výstavby, nájemní index a obsazenost | Příliv obyvatel zvyšuje poptávku. Výstavba reaguje pomaleji. Rostoucí náklady mohou snížit přitažlivost regionu pro přistěhování. |
| Zemědělství | Souhrnná sezonní produkce jídla, voda, zásoby a ztráty | Při sklizni přičti potvrzenou produkci v jednotkách jídla. Nedostatek vody či dřívější mráz upraví produkci. Zásoby, dovoz a dostupnost dopravy určí tlak na cenu jídla. |
| Přírodní katastrofy | Dlouhodobé ohrožení, podíl zasažené kapacity, odolnost, finanční škoda a tempo obnovy | Jedna povodeň může mít různý dopad ve více krajích. Obnovu omez financemi a kapacitou stavebnictví. Ztrátu již odečtenou z výroby podruhé neodečítej z HDP. |
| Voda a životní prostředí | Dostupné zdroje, spotřeba, kvalita ovzduší, zatížení a dohody sousedů | Sucho omezí výnos a některá odvětví. Dlouhodobá zátěž se projeví ve zdraví. Povodí je společný rizikový faktor pro kraje. |
| Technologie | Výzkum, dostupné znalosti, kvalifikace, financování a používaná úroveň v odvětvích | Podle oddílu 4.2.11 se znalosti zavádějí postupně. Rozdíly mezi regiony závisejí na vzdělání, investicích a infrastruktuře. |
| Cestovní ruch | Sezona, náklady návštěvy, lůžkonoci, dostupná osobní doprava a útrata | Podle oddílu 4.2.12 ovlivní tržby, zaměstnanost a zatížení služeb. Příjezd turistů nemění trvalou populaci. |
| Instituce a informace | Účinnost správy, důvěra, dostupnost médií, přesnost a stáří statistik | Zákon, rozpočtové krytí a skutečné provedení mají vlastní termíny. Vláda může reagovat pozdě nebo podle odhadu, který bude později zpřesněn. |

**Veřejné investice** · Stát může při doloženém nedostatku financovat nové dopravní zařízení nebo rozšířit kapacitu dopravy, škol či nemocnic. Výběr, schválenou měsíční částku i tempo aktivní výstavby ovlivňuje program právě vládnoucího kabinetu. U koalice váží programy počty mandátů. Samostatně zohledni příjmy, dluh a dostupnost dodávek. Dodané stavební vstupy jednou započti jako veřejnou investici ve výdajovém HDP a v rozpočtu. Kapacitu zpřístupni po dokončení. U škol a nemocnic mají vlastní pravidla provozní výdaje, personál a přijetí žáků nebo pacientů. Hráči ukaž proběhlé platby, stav stavby a skutečně uvedenou kapacitu.

#### 4.4.1 Trvalé vlastnosti krajiny a dočasné podmínky

Terén ovlivňuje svět od prvního dne i při zapnuté politické mapě. Rozliš dva druhy údajů. **Region** má souhrnné vlastnosti krajiny. **Vazba dvou území** má obvyklou dostupnost, která může být jiná pro každého souseda. Jedna řeka může podporovat vodní dopravu a při povodni současně omezit spojení mezi regiony.

| Typ krajiny | Jak se může projevit v simulaci |
|---|---|
| Hory, vysočiny a údolí | Členitost ovlivní náklady na rozšíření dopravní sítě, dostupnost služeb a propojení se sousedy. Sezónní sníh může omezení dočasně zvýšit. Samotná vysoká nadmořská výška nerozliší rovnou náhorní plošinu od členitých hor. |
| Pouště a suché oblasti | Dostupnost vody omezí rozsah zavlažování a potenciál zemědělství. Při odhadu dopravní dostupnosti zohledni existující infrastrukturu. Suchá oblast s fungující dopravou může být dobře propojená. |
| Řeky, jezera a záplavové nížiny | Dostupnost vody pro spotřebu a závlahy, možnost vodní dopravy tam, kde je doložena, a společné riziko povodní či sucha. Ulož souvislost s povodím bez vytváření další správní úrovně. |
| Nížiny, stepi a zemědělská krajina | Podíl využitelné půdy spolu s vláhou a klimatem omezuje pěstební plochu. Skutečná úroda nadále vychází z oseté plochy a výnosu. |
| Lesy a mokřady | Podíl lesního porostu vstupuje do odhadu lesních zdrojů. Dlouhodobé zamokření může ovlivnit dostupnost území a náklady na stavbu. |
| Pobřeží a ostrovy | Pobřeží umožní námořní vazby podle skutečné přepravní kapacity. U izolovaných regionů se výpadky námořní dopravy projeví v dodávkách a cenách. |

**Dostupnost spojení** · Použij normalizovanou běžnou dostupnost vazby a dočasnou změnu pro dané období. Pro první model platí `aktuální dostupnost = běžná dostupnost × dočasný faktor`, obě vstupní hodnoty jsou mezi 0 a 1. Bez mimořádného omezení je dočasný faktor 1. Nula znamená úplnou nedostupnost v daném režimu dopravy. Koeficienty jsou kalibrovatelné herní hodnoty, nikoli měřené rychlosti.

Upřednostni doloženou běžnou dostupnost, která už zohledňuje krajinu a infrastrukturu. Kde údaj chybí, odhadni jej z členitosti, povrchu, vodních překážek a kvality propojení, odhad označ a ukaž jeho složky. Když nejsou ani podklady pro odhad, označ údaj jako neznámý a použij zdokumentovaný neutrální výchozí vliv. Stejnou překážku započti pouze jednou. U již změřené běžné kapacity dopravy uplatni jen změnu oproti běžnému stavu.

**Události** · Využij existující sucho, povodeň a omezení dopravní kapacity. Jeden jev má jedno ID a může ovlivnit několik vazeb či regionů. Pro každý dotčený ukazatel vyhodnoť stejnou příčinu jen jednou. Po skončení události odeber její dočasný vliv. Trvalé škody zůstávají součástí stavu infrastruktury až do obnovy. Překryv dvou omezení nesmí po odeznění prvního vymazat účinek druhého.

### 4.5 Jak se rozhodují státy

Vláda používá dostupné údaje ke dni rozhodnutí. Uchovej den měření i den zveřejnění. Oprava statistiky smí změnit další rozhodnutí, minulá odůvodnění zůstanou dohledatelná. Při neexistenci centrální vlády posuzuj pouze pravomoci skutečně ponechané regionům.

1. Na začátku měsíce sestav přehled problémů z informací dostupných danému aktérovi. Při naléhavé události povol mimořádné zasedání.
2. Navrhni omezenou množinu možností včetně zachování stavu. Při zdražení energie zvaž například cílenou podporu, snížení daně, novou dovozní smlouvu nebo dlouhodobou investici.
3. Vyřaď nepřípustné návrhy. U ostatních odhadni dopad za 3, 12 a 36 měsíců na životní úroveň, finance, politickou podporu, stabilitu a zahraniční závazky. Použij jednoduchý odhad s nejistotou, aby nebylo nutné simulovat celou budoucnost pro každou volbu.
4. Preference aktérů dej do konfigurovatelných vah. Zohledni rozdíl mezi jejich cílovým profilem a praxí v každém tématu podle důležitosti tématu pro daného aktéra. Započítej cenu změny, předchozí sliby, koaliční kompromisy a čas do voleb. Proveď hlasování nebo schválení, naplánuj účinnost a zkontroluj, zda dvě opatření neutrácejí tytéž prostředky.
5. Zveřejni stručné odůvodnění, nejbližší zamítnutou alternativu a později skutečný výsledek. Zabraň každodennímu obracení politiky pomocí lhůt, nákladů a setrvačnosti.

Základní rozhodování implementuj lokálně pomocí pravidel a hodnocení variant. Jazykový model může později stylisticky upravit zprávu z ověřených údajů. Běh světa nesmí záviset na síťové službě.

### 4.6 Jak se události promítají do světa a statistik

**Povinné pravidlo pro každý modul** · Ke každé věcné události patří změna uloženého stavu nebo doložené rozhodnutí s výsledkem. Z tohoto stavu se počítají ukazatele, nad nimi vznikají časové řady a zprávy. Zpráva sama nic nepřičítá. Pokud se nic nezměnilo, například neprošel zákon, eviduj výsledek hlasování a zachovej původní sazby. Pokud připravená reakce odvrátí očekávanou škodu, uveď to v detailu události.

1. **Původ** · Rozliš plánovaný děj, vyústění předchozího vývoje, rozhodnutí aktéra, náhodný podnět a od M8 zásah hráče. Volby v řádném termínu, splatnost dluhu nebo účinnost zákona již mají datum. Náhodná může být účast, přijetí nabídky nebo konkrétní překvapení.
2. **Rozsah** · Zapiš stabilní ID, datum vzniku a účinnosti, místo, účastníky, zasažené státy a regiony a odkazy na příčiny. U přeshraniční události vytvoř jeden společný záznam a dílčí dopady podle zemí. Při zveřejnění pozdější zprávy o téže události nevytvářej další škodu.
3. **První účinek** · Změň konkrétní stav, například počet pracovních míst, dodané tuny, délku přepravy, sazbu, členství nebo obsazení úřadu. Účinek může být jednorázový, dočasný, postupný nebo trvat až do zrušení rozhodnutí. Při překryvu dvou opatření odděl jejich příspěvky. Po skončení jednoho neobnovuj bezmyšlenkovitě původní hodnotu před oběma.
4. **Přepočet** · Nejprve vyrovnej peníze, zásoby a přesuny. Potom vypočti regionální ukazatele a z jejich příslušných základů celostátní hodnoty. Událost s poklesem zaměstnanosti nepřičítá další ruční postih k národní míře nezaměstnanosti.
5. **Historie** · Pro každou vysvětlovanou změnu zachovej jednotku, období, ID území, výchozí hodnotu, výsledek a hlavní příčiny. Opožděné následky připoj po jejich potvrzení.

**Proklik oběma směry** · Kliknutí na událost ukáže přímý dopad a následky potvrzené k datu pohledu. Kliknutí na bod grafu ukáže základ výpočtu, souběžné události a doložené příspěvky. U nelineárních dopadů neslibuj přesný podíl jednotlivých příčin. Uživatel může porovnat zasažený region s celou zemí a přepnout pohled na 1, 5, 20 let nebo celou historii.

**Kalibrace náhody** · Nejprve ověř podmínku a odstup od posledního výskytu. Pro způsobilý případ s výchozí šancí p a nezáporným koeficientem rizika m použij `pSkutečná = 1 − (1 − p)^m`. Výchozí m je 1. Pokud region v průmyslovém útlumu splňuje podmínku a souběh dalších problémů zdvojnásobí riziko, výchozí 2 % ročně se změní na 3,96 %. Při m = 0 je výsledek vždy nula. Použité faktory ukládej vedle losu. Stejný problém nezapočítej současně do vstupní podmínky i násobitele bez výslovného zdůvodnění.

U ročních a čtvrtletních šancí vyhodnoť pouze způsobilou dobu. Při dělení pravděpodobnosti do kratších kroků vytvoř nejvýše jeden výskyt pro stejný typ, objekt a původní období. Prodleva do prvního účinku i minimální odstup mezi událostmi se počítají od vzniku. I po uplynutí odstupu zkontroluj, zda stejný jev na daném objektu ještě netrvá. Při denním kroku a konstantních podmínkách použij `1 − (1 − pSkutečná)^(1 / počet dní v období)`. Započti přestupné roky. Nepřidávej další los při roční uzávěrce. U voleb, školního roku nebo sezony proveď jediný los v definovaném vhodném okamžiku. Události soutěžící o tentýž zdroj řeš společně. Při již existující přírodní události nepouštěj druhý nezávislý generátor téhož jevu.

**Četnost v měřítku světa** · Při 2 % ročně ve 100 způsobilých regionech očekávej přibližně 2 výskyty za rok, pokud se každý může projevit jen jednou a podmínky se nemění. Při nezávislosti je šance alespoň jednoho výskytu asi 86,7 %. Stejnou pravděpodobnost pro celý svět vyhodnocuj pouze jednou za svět. U dvojic zemí použij jednu neuspořádanou dvojici s konkrétními rolemi účastníků. Následky směruj podle situace. Pro zprávy vybírej nejvýznamnější děje, ostatní slučuj do přehledů. Filtrování zpráv nesmí měnit průběh simulace.

### 4.7 Katalog 60 událostí

Tento oddíl zachovává původní referenční definice. Živý World 2000 používá rozšířený katalog 500 typů a podmínky popsané v [M5](M5.md#pseudonáhodné-události).

Zdrojem pro import je `svet-2000-udalosti.json` ve verzi schématu 2. Pravděpodobnosti jsou ilustrativní. Klíče `country` a `region` označují stát a ADM1. Klíče `pair` a `regionPair` vybírají vazbu dvou států nebo dvou regionů. Klíč `world` spouští jeden společný jev. Vždy rozepiš dopady do příslušných států nebo regionů. Losuj jen pro existující způsobilé vazby. Ve státě bez regionů použij u místně relevantního jevu jeden státní výpočet, pokud ho scénář výslovně povoluje. Dvojici regionů bez obou konců přeskoč.

Při přechodu ze schématu 1 použij nové rozsahy, období a podmínky podle stejného ID události. Zachovej uloženou historii. Technický klíč typu události nikdy nevyžaduje evidenci konkrétního podniku nebo zařízení. Pole `metricsToObserve` vybírá ukazatele pro kontrolu výsledku. Změnu provádí pravidlo v C# nad souhrnnými daty. Při úpravě katalogu obnov následující přehled automaticky.

#### Politika a společnost

| Událost | Základní šance | Rozsah a období | Podmínka | První účinek |
|---|---:|---|---|---|
| Spor uvnitř koalice | 6 % | stát · čtvrtletí | Koalice jedná o sporné reformě | Otevři jednání o pozměňovacím návrhu. |
| Odhalení nesrovnalostí ve veřejných výdajích | 3 % | stát · rok | Kontrola zjistila nevyjasněné výdaje státu | Zveřejni rozsah nálezu a dočasně omez čerpání dotčené části rozpočtu. |
| Nečekaná rezignace ministra | 4 % | stát · rok | Kabinet má obsazená ministerstva | Zapiš změnu složení vlády a spusť nástupnictví ve funkci. |
| Regionální petice | 8 % | region první úrovně · čtvrtletí | V kraji dlouhodobě klesá dostupnost veřejných služeb | Zvyš politickou váhu tématu v regionu. |
| Neobvykle vysoký zájem o volby | 12 % | stát · jedny volby | Probíhá soutěžní volba před uzavřením účasti | Uprav očekávanou účast v regionech do výše oprávněných voličů. |
| Překvapivý kompromis opozice a vlády | 7 % | stát · čtvrtletí | Vláda a opozice vyjednávají o stejné reformě | Předlož kompromis k hlasování. |

#### Hospodářství a trh práce

| Událost | Základní šance | Rozsah a období | Podmínka | První účinek |
|---|---:|---|---|---|
| Propad průmyslové zaměstnanosti | 2 % | region první úrovně · rok | Klesá průmyslová výroba a využití kapacit v regionu | Sniž souhrnnou kapacitu průmyslu a přepočti počet pracovních míst. |
| Příliv zahraničních investic | 5 % | region první úrovně · rok | Region má využitelnou kapacitu a pracovní sílu | Zvyš objem dojednaných investic s postupným čerpáním. |
| Nečekaně úspěšná turistická sezona | 10 % | region první úrovně · sezona | Začíná turistická sezona a existují volná lůžka | Zvyš příchozí poptávku do výše dostupné kapacity. |
| Zpřísnění úvěrových podmínek | 4 % | stát · čtvrtletí | Roste podíl nesplácených úvěrů | Změň nabídku nových úvěrů na omezenou dobu. |
| Dohoda o mzdách v odvětví | 15 % | stát · čtvrtletí | Celostátní mzdová jednání v odvětví umožňují dohodu | Uprav dohodnuté tempo růstu mezd v daném odvětví. |
| Bankovní krize | 0,5 % | stát · rok | Vysoký podíl nesplácených úvěrů a slabý kapitál bankovního sektoru | Zhorši celostátní dostupnost úvěrů a eviduj případné náklady finanční stabilizace. |

#### Diplomacie a mezinárodní obchod

| Událost | Základní šance | Rozsah a období | Podmínka | První účinek |
|---|---:|---|---|---|
| Nabídka obnovení diplomatických vztahů | 4 % | dvojice států · čtvrtletí | Přerušené vztahy a existující prostředník | Doruč protistraně návrh setkání. |
| Nabídka dohody o sdílení vody | 8 % | dvojice států · rok | Společné povodí bez platné dohody | Předlož návrh rozdělení vody. |
| Dočasné zdržení na hranici | 3 % | dvojice států · čtvrtletí | Existují aktivní přeshraniční přepravy | Odlož část přeshraničního toku zboží do dalšího období. |
| Společný stipendijní program | 6 % | dvojice států · rok | Existuje akademická spolupráce a prostředky | Nabídni financování studentské výměny. |
| Nabídka nezávislého prostředníka | 10 % | dvojice států · čtvrtletí | Dva státy vedou spor bez prostředníka a existuje vhodný třetí aktér | Nabídni zprostředkování všem stranám. |
| Nabídka částečného odpuštění dluhu | 2 % | dvojice států · rok | Existuje nesplacený mezivládní úvěr a dlužník v tísni | Předlož variantu restrukturalizace věřiteli a dlužníkovi. |

#### Demografie, bydlení a služby

| Událost | Základní šance | Rozsah a období | Podmínka | První účinek |
|---|---:|---|---|---|
| Zvýšený zájem vystěhovalců o návrat | 6 % | region první úrovně · rok | Region má diasporu a obnovuje se zaměstnanost | Zvyš předpokládaný zpětný migrační tok do regionu. |
| Nečekaný zájem o studium | 10 % | region první úrovně · rok | Region má volnou studijní kapacitu | Zvyš souhrnnou poptávku po vzdělání v regionu. |
| Zpoždění nové bytové výstavby | 7 % | region první úrovně · čtvrtletí | Výstavbu v regionu omezuje nedostatek vstupů | Přesuň část očekávané nové bytové kapacity do dalšího období. |
| Rychlejší zlepšení spojení mezi regiony | 5 % | dvojice regionů · rok | Mezi regiony probíhá financované rozšíření dopravní kapacity | Posuň termín zlepšení dostupnosti obou regionů. |
| Dodatečná místa ve školkách | 8 % | region první úrovně · rok | Region má neuspokojenou poptávku a dost prostředků i personálu | Zvyš využitelnou krajskou kapacitu předškolního vzdělávání. |
| Náhlý příliv poptávky po nájmech | 4 % | region první úrovně · rok | Nízký podíl volných bytů a kladné migrační saldo | Zvyš regionální poptávku po nájemním bydlení. |

#### Příroda a zemědělství

| Událost | Základní šance | Rozsah a období | Podmínka | První účinek |
|---|---:|---|---|---|
| Mimořádně příznivý vývoj úrody | 8 % | region první úrovně · sezona | V regionu je příznivá půdní vláha před sklizní | Zvyš souhrnnou produkci jídla při sklizni. |
| Pozdní mráz | 3 % | region první úrovně · sezona | Riziko jarních mrazů v období růstu plodin | Zaznamenej společnou odchylku pro zasažené regiony. |
| Dlouhé sucho v povodí | 4 % | region první úrovně · rok | Dlouhodobý deficit srážek v regionu | Propoj dopad sucha na zásoby vody v regionech téhož povodí. |
| Významná povodeň | 1,5 % | region první úrovně · rok | Vysoký odtok a zranitelnost regionu vůči záplavám | Pod společným ID odhadni škody ve všech zasažených regionech. |
| Silné zemětřesení | 0,15 % | region první úrovně · rok | Region má zvýšené seismické riziko | Zohledni podíl zasažených obyvatel a souhrnné škody na majetku. |
| Rychlejší obnova sadů | 5 % | region první úrovně · rok | Probíhá obnova po škodě a jsou dostupné vstupy | Zkrať odhadovanou dobu obnovy produkce ovoce v regionu. |

#### Technologie a světové události

| Událost | Základní šance | Rozsah a období | Podmínka | První účinek |
|---|---:|---|---|---|
| Výzkumný průlom v energetice | 1 % | stát · rok | Existuje dlouhodobě financovaný výzkumný program | Zpřístupni novou možnost investice do technologie. |
| Potvrzení nového ložiska | 2 % | region první úrovně · rok | Region má vhodné geologické podmínky a výdaje na průzkum | Aktualizuj údaje o doložených zásobách bez okamžité těžby. |
| Grant na připojení odlehlé oblasti | 5 % | region první úrovně · rok | Region má nízké pokrytí a přístup k financovanému programu | Rezervuj rozpočtové prostředky pro zvýšení regionálního pokrytí internetem. |
| Nečekaný pokles světové nabídky ropy | 3 % | celý svět · rok | Světový trh s ropou má aktivní producenty | Dočasně sniž část nabídky vybraných producentských zemí. |
| Vlna dostupného zahraničního kapitálu | 4 % | celý svět · rok | Funguje mezinárodní úvěrový trh s volnými prostředky | Zvyš ochotu věřitelů nabízet financování v mezích jejich zdrojů. |
| Rozsáhlé zpoždění námořní přepravy | 1,5 % | celý svět · rok | Probíhá námořní obchod | Odlož část objemu námořního dovozu pod společným ID do příštího období. |

#### Vzdělání a kvalifikace

| Událost | Základní šance | Rozsah a období | Podmínka | První účinek |
|---|---:|---|---|---|
| Neobsazená učitelská místa | 5 % | region první úrovně · školní rok | Začíná školní rok a část úvazků nemá zajištěnou náhradu | Sniž využitelnou regionální kapacitu výuky podle chybějících úvazků. |
| Nabídka odborné praxe od firem | 8 % | region první úrovně · školní rok | V regionu je poptávka po odborném vzdělání a volná školitelská kapacita | Zvyš nabídku praxe v regionálním vzdělávacím programu. |
| Mimořádný zájem o rekvalifikaci | 4 % | region první úrovně · čtvrtletí | V regionu klesá zaměstnanost a existuje rekvalifikační program | Zvyš regionální poptávku po rekvalifikaci. |
| Společný výzkumný grant univerzit | 3 % | dvojice států · rok | Oba státy spolupracují ve výzkumu a mají volné prostředky | Rezervuj objem společného financování výzkumu. |

#### Doprava a dostupnost

| Událost | Základní šance | Rozsah a období | Podmínka | První účinek |
|---|---:|---|---|---|
| Omezení dopravní kapacity mezi regiony | 1,5 % | dvojice regionů · rok | Meziregionální dopravní spojení má nízkou spolehlivost | Dočasně sniž souhrnnou kapacitu spojení. |
| Rozšíření železniční dopravy | 6 % | dvojice regionů · čtvrtletí | Vysoké využití železnice mezi regiony a dostupné financování | Zvyš souhrnnou meziregionální přepravní kapacitu. |
| Přetížení námořní dopravy | 4 % | region první úrovně · čtvrtletí | Pobřežní region překračuje běžnou kapacitu odbavení | Prodluž průměrnou dobu odbavení námořních toků. |
| Dohoda o společném jízdném | 7 % | dvojice regionů · rok | Regiony dohodly financování integrovaného tarifu | Uprav průměrné jízdné mezi regiony. |

#### Zdravotnictví a péče

| Událost | Základní šance | Rozsah a období | Podmínka | První účinek |
|---|---:|---|---|---|
| Nedostatek zdravotnického personálu | 3 % | region první úrovně · čtvrtletí | Region má nízkou personální rezervu a vysoké využití péče | Dočasně sniž souhrnnou dostupnou kapacitu péče. |
| Návrat odborníků po studiu v zahraničí | 5 % | region první úrovně · rok | V regionu je poptávka po kvalifikovaných pracovnících ve zdravotnictví | Zvyš očekávaný návrat kvalifikovaných pracovníků podle regionálních podmínek. |
| Dohoda o meziregionální zdravotní péči | 8 % | dvojice regionů · rok | Jeden region má převis poptávky a druhý volnou kapacitu | Zvyš dostupný objem péče přes hranici regionů. |
| Dodatečné financování dlouhodobé péče | 4 % | stát · rok | Existuje rozpočtová rezerva, neuspokojená potřeba a dostupný personál | Zvyš financovanou kapacitu péče v regionech podle potřeby. |

#### Kriminalita, policie a veřejný život

| Událost | Základní šance | Rozsah a období | Podmínka | První účinek |
|---|---:|---|---|---|
| Vlna podvodů | 3 % | region první úrovně · čtvrtletí | Existuje doložená série souvisejících hospodářských škod a mimořádná vlna ještě neprobíhá | Na dva měsíce zvyš očekávaný výskyt nových podvodů nad běžný stav. |
| Snazší podávání oznámení | 12 % | region první úrovně · rok | Schválená a financovaná změna čeká na zavedení ve službách regionu | Uveď změnu v účinnost a zvyš dostupnost oznamování. |
| Zveřejnění průzkumu zkušeností s kriminalitou | 25 % | stát · rok | Průzkum má hotový sběr a publikace nemá pevný termín | Zveřejni výsledky včetně období a nejistoty a přepočti odhad neoznámené kriminality. |
| Změna metodiky evidence | 4 % | stát · rok | Probíhá schválená revize klasifikace bez pevného data účinnosti | Přepni verzi evidence na začátku následujícího celého období a označ zlom v řadě. |
| Mimořádná vlna odchodů od policie | 5 % | region první úrovně · rok | Nejméně tři uzávěrky trvá neobsazenost a přetížení, existují obsazená místa | Zvyš souhrn mimořádných odchodů do výše skutečného stavu. |
| Nezávislý přezkum stížností | 10 % | stát · čtvrtletí | Oprávněný nezávislý orgán může přezkoumat nevyřízené stížnosti a řízení dosud neběží | Otevři přezkum s termínem a rozsahem bez předjímání výsledku. |
| Dočasné posílení soudní administrativy | 10 % | region první úrovně · rok | Roste zásoba neuzavřených věcí a existují schválené peníze i dostupní pracovníci | Na tři měsíce uveď do provozu skutečně obsazenou dodatečnou kapacitu soudů. |
| Pokojné veřejné shromáždění | 12 % | region první úrovně · čtvrtletí | Existuje neuzavřený místní požadavek bez oznámené akce na stejné téma | Založ pokojnou fázi nebo ji připoj ke stávajícímu požadavku. |
| Časově omezená stávka | 6 % | region první úrovně · čtvrtletí | Pracovní spor trvá po skončení jednání, existují dotčené pracovní hodiny a stávka nemá určený termín | Zapiš skutečně neodpracované hodiny v dotčeném odvětví a termín přezkumu. |
| Nová epizoda nepokojů | 2,5 % | region první úrovně · čtvrtletí | Je doložen samostatný závažný místní incident, přetrvává nevyřešené napětí a nejde o již evidované nepokoje | Založ epizodu nepokojů a otevři záznam o rozsahu dopadů. |
| Nabídka občanského zprostředkování | 18 % | region první úrovně · čtvrtletí | Existuje otevřený spor, dostupný prostředník a dosud se nejedná jeho prostřednictvím | Předlož stranám nabídku jednání a stanov termín odpovědi. |
| Dohoda o řešení místního sporu | 15 % | region první úrovně · čtvrtletí | Strany již jednají, návrh má potvrzené krytí a termín přijetí není určen | Zaznamenej přijaté závazky, odpovědnost a lhůtu pro kontrolu jejich splnění. |

### 4.8 Volitelná zpřesnění bez další úrovně simulace

Tyto návrhy nemění podmínky dokončení etap M0–M6. Začni prvními třemi, až budou fungovat související ukazatele. Každé pravidlo musí jít ověřit odděleně. Využij stávající časové řady, rozhodnutí a vazby mezi územími. Katalog náhodných událostí kvůli nim nerozšiřuj.

#### 1. Svět má minulost už při spuštění

Tam, kde jsou data, přidej ke stavu k 1. 1. 2000 krátkou historii z let 1997–1999. Stačí vývoj nezaměstnanosti, reálných příjmů a cen, datum nástupu vlády a poslední výsledky voleb. Doplň probíhající recesi, platné dohody a rozpracované reformy jen v doloženém rozsahu. Na časové ose odliš historická data od výsledků běhu. Z ročních dat nevyráběj smyšlené měsíční výkyvy. Pokud minulost chybí, vyhodnocuj trend až po získání dostatku údajů.

**Příklad** · Dva regiony mají na začátku roku 2000 nezaměstnanost 8 %. V prvním klesla z 12 %, ve druhém vzrostla ze 4 %. V detailu uvidíš u stejné hodnoty zlepšení o 4 a zhoršení o 4 procentní body. Historickou změnu už podruhé neúčtuj do počtu pracovních míst.

#### 2. Kde vzniká produkce a kde bydlí lidé, kteří ji vytvářejí

Regionální přidanou hodnotu připisuj místu výroby. Mzdový příjem obyvatel počítej podle bydliště. Na existující vazbě dojížďky stačí objem mezd dojíždějících, případně jeho označený odhad z počtu dojíždějících a průměrné mzdy. Při převodu mzdového objemu podle pracoviště na příjmy podle bydliště odečti mzdy přijíždějících a přičti mzdy vyjíždějících. Pokud už statistika měří příjmy podle bydliště, převod vynech. Místo skutečných nákupů není nutné sledovat.

**Kontrola** · Je-li z pražského objemu mezd 1 000 milionů Kč vyplaceno 120 milionů obyvatelům Středočeského kraje, při nulových ostatních tocích připadá na pražské rezidenty 880 milionů. Druhý region získá k vlastním příjmům 120 milionů. Celostátní objem mezd, HDP i počet obyvatel se samotným přepočtem nezmění. V mapě lze přepnout mezi „HDP na obyvatele“ a „Příjem obyvatel“.

#### 3. Za co voliči připisují odpovědnost vládě

U podpory vlády sleduj vedle životní úrovně také vývoj od převzetí moci. Ukaž, jak si vede země vůči stabilní skupině srovnatelných ekonomik. Vyber je předem podle dostupných dat a hospodářských vazeb, aby výběr nezávisel na výsledku. Porovnávej tentýž reálný ukazatel za stejně dlouhé období. Tento vliv může být slabý nebo nulový. Sílu odvoď od dostupnosti informací a jasnosti odpovědnosti vlády za danou oblast. Pokud je srovnání nedostupné, vynech je.

**Kontrola** · V obou testech klesne domácí reálný příjem o 2 %. Když srovnatelné země ztratí 5 %, domácí vývoj je relativně o 3 procentní body lepší. Když získají 1 %, je o 3 body horší. Při zapnutém srovnávání se může lišit hodnocení vlády. Kupní síla i základní skóre spokojenosti zůstanou v obou testech stejné. Volby dál vyhodnocuj obvyklým postupem.

#### Další možnosti podle přínosu

| Návrh | Jak jej zapojit bez nových aktérů | Jak poznat správný výsledek |
|---|---|---|
| Vyjednávání v koalici | Ke koaliční dohodě ulož pár společných priorit a sporných bodů. Před hlasováním o reformě ověř podporu konkrétního návrhu. Umožni ústupek, podporu části opozice či odklad. | Koalice se 110 z 200 mandátů má po odmítnutí 15 poslanců jen 95 hlasů. Při požadavku 101 hlasů potřebuje šest dalších. Sleduj pouze počty za strany. |
| Údržba infrastruktury | Rozděl výdaje na údržbu a rozšiřování. Za region veď jediný údaj o technickém stavu dopravní sítě. Dlouhodobý nedostatek údržby postupně snižuje spolehlivost. | Dva kraje se stejnou kapacitou mohou mít rozdílnou četnost zpoždění. Doplnění rozpočtu obnoví stav postupně. Dočasná porucha se po skončení neodečítá znovu. |
| Rozdílné možnosti krajů financovat služby | Tam, kde to pravidla země umožňují, rozděl stanovenou částku podle mezery mezi potřebami regionu a jeho příjmovou kapacitou. Zobraz vlastní příjmy, převody a skutečné pokrytí služeb odděleně. | Při mezerách 30 a 70 a fondu 50 dostanou kraje 15 a 35. Stát vydá právě 50. Konsolidované příjmy tím nevzrostou. Při nulové mezeře se fond nemusí vyčerpat. |

**Jak rozhodnout, co ponechat** · Uprav vždy jedno pravidlo a porovnej dva malé scénáře se stejnými ostatními vstupy. V detailu území musí být vidět příčina, časový odstup a výsledek. Pokud nové pravidlo pouze znovu započítává existující účinek, slouč je s původním. Číselné příklady jsou kontrolní zadání, nikoliv odhady dobových hodnot.

## 5. Referenční scénáře a početní pravidla

Následující čísla slouží k testování. Nepředstavují historická měření Česka. Pro izolované testy vypni nesouvisející vlivy.

### Spuštění kontrolních scénářů

Soubor `svet-2000-scenare.json` obsahuje pole `scenarios`. Scénáře `tax_response` a `two_regions_15_days` odpovídají přesně příkladům dále v tomto oddílu. Zbývajících devět ověřuje kriminalitu a veřejný život. Každý scénář má jedinečné `id`, druh `kind`, český popis, vstupy `inputs` a kontrolní výsledky `expected`. Všechny jsou nezávislé. Spusť je na čistém testovacím světě. Hodnoty `expected` načti pouze v porovnávací části testu. Vstup s neznámou verzí, druhem nebo referencí odmítni s uvedením ID, cesty a důvodu. Časová období v letech a měsících se řídí simulačním kalendářem. Vstupní dny v časové ose začínají jedničkou.

Doplň příkaz `WorldSim.Cli verify-scenarios --file svet-2000-scenare.json`. Volitelné `--id` vybere jeden případ. Načti katalog událostí ze stejného adresáře. Výstup uvede skutečnou a požadovanou hodnotu i první odchylku. Při neúspěchu skonči s nenulovým kódem. Pro M1 ověř daňový příklad, pro M2 zahrň devět případů veřejného života, od M4 vyžaduj celou sadu. Pro M2 stačí u pravděpodobnosti otestovat obecný přepočet a způsobilost. M5 navíc vyžaduje skutečné obsloužení všech katalogových událostí. Další testy v tomto dokumentu jsou zadány přímo textem a nepotřebují zvláštní soubor.

### Kriminalita a veřejný život na příkladech

| ID scénáře | Co má agent prokázat |
|---|---|
| `trust_and_reporting` | Ze 1 000 skutků při 40% oznamování vzniká 400 oznámených a při 90% evidenci 360 evidovaných. Z 900 skutků při 60% oznamování a stejné evidenci vzniká 540 a 486. Bez dalších záznamů klesne výskyt o 10 %, evidence vzroste o 35 %. Neoznámených je 600 a 360, oznámených bez evidence 40 a 54. |
| `police_and_courts` | Z počátečních 220 a 486 nových věcí vyřídí policie při 30 úvazcích, výkonu 16 a disponibilitě 87,5 % celkem 420. Zbývá 286. Z 260 objasněných věcí přejde 170 k soudu, dalších 160 věcí policie uzavřela bez objasnění. Soudu zbude 90 + 170 + 20 − 150 = 130 věcí. |
| `old_cases` | Při počáteční zásobě 160 a 40 nových věcech lze uzavřít 200 věcí, z toho 140 objasněných. Podíl 140 / 40 se nesmí zobrazit jako objasněnost nových věcí. |
| `comparable_rates` | Roční míry 400 a 100 na 100 000 při populacích 100 000 a 900 000 dají za stát 130 na 100 000. |
| `peaceful_assembly` | Petice, pokojná účast 12 000 lidí, jednání, dohoda a splnění desátý den mají jedno téma. Jeden den shromáždění, žádné nepokoje, žádná kriminalita odvozená z účasti. |
| `strike_balance` | Ze 100 000 hodin je 6 000 nedostupných z jiných důvodů. Stávka zasáhne 8 000 hodin, z nichž se 2 000 překrývá. Zbývá 88 000 skutečně odpracovaných hodin. |
| `independent_incident` | Ve stejný den proběhne pokojné shromáždění a samostatný potvrzený incident. Druhé doručení stejného ID nezvýší 120 hodin výpadku. Po nesplnění dohody zůstane jeden otevřený závazek. |
| `conditional_occurrence` | Pro `civil_disorder` je při nesplnění podmínek šance nulová. Při splnění podmínek, základu 2,5 % za čtvrtletí a násobiteli 2 vychází 4,9375 % za čtvrtletí. Denní pravděpodobnost odvoď na 91 dní podle oddílu 4.6. |
| `late_revision` | V únoru je známo 480 lednových skutků. Březnová oprava ledna o +6 dorazí dvakrát se stejným ID. Opravená řada ukáže 486, historický únorový pohled 480. Březnový výskyt se nezvýší. |

### Praha a Středočeský kraj

| Území | Pracovní síla | Nezaměstnaní před změnou | Nezaměstnaní po změně | Míra po změně |
|---|---:|---:|---:|---:|
| Středočeský kraj | 100 000 | 6 000 | 6 900 | 6,90 % |
| Hlavní město Praha | 200 000 | 8 000 | 8 000 | 4,00 % |
| Zbývajících 12 krajů dohromady | 700 000 | 46 000 | 46 000 | 6,57 % |
| **Česko** | **1 000 000** | **60 000** | **60 900** | **6,09 %** |

Při propadu zaměstnanosti ve Středočeském kraji přibylo 900 nezaměstnaných při stejné pracovní síle. Krajská míra se zvýší o 0,90 procentního bodu a česká o 0,09 bodu. Praha zůstane na 4 %. Celostátní výsledek je podíl součtů. Ostatních dvanáct krajů je sloučeno pouze v této ukázkové tabulce.

- **Dojížďka** · Z kraje do Prahy dojíždí 12 000 lidí. Kapacita spojení klesne o čtvrtinu z 12 000 na 9 000. Bez možnosti náhradní dopravy zbývá 3 000 lidí bez dostupného spojení. Ani jednomu území neupravuj počet obyvatel. Změnu pracovních míst posuď zvlášť podle délky omezení.
- **Stěhování** · Pokud se do Prahy přestěhuje 300 obyvatel Středočeského kraje, kraj jich ztratí 300 a Praha získá 300. Celostátní přírůstek je nula. V mezinárodním případě se o stejné množství změní počty v obou státech opačnými směry.
- **Zdravotnictví** · Region potřebuje měsíčně 10 000 výkonů a zvládne 9 000. Soused má 600 volných výkonů a spojení dovolí využít 400. Uznaná péče činí 9 400, zbývá 600 neuspokojených výkonů a sousedovi 200 volných. Rozliš místo poskytnutí a bydliště příjemců při statistickém součtu.
- **Školství** · Při zájmu o 10 000 míst, prostorové kapacitě 9 500 a personálním limitu 8 800 je dostupných 8 800 míst. Zvýšení samotné prostorové kapacity na 10 500 počet přijatých nezvýší.
- **Sucho** · Při 10 000 ha, běžném výnosu 5 t/ha a jeho snížení o 20 % přibude po sklizni 40 000 t. Škodu 10 000 t neodečítej znovu ze skladu. Při zasažení více regionů připoj všechny záznamy k jedné události.
- **Mezinárodní pomoc** · Příslib 100, schválení 80 a dodání 50 znamenají 50 jednotek skutečně přijaté pomoci. Při použití 30 na obnovu zbývá 20 k dispozici. Další dodávky se vykazují až při přijetí.

### Tematická mapa dvou regionů

Pro početní test mají oba regiony stabilní počet obyvatel po celý sledovaný rok. Použij stejnou měnu a cenovou základnu.

| Území | Obyvatelé | Souš | Roční HDP | HDP na obyvatele | Hustota |
|---|---:|---:|---:|---:|---:|
| Region A | 100 000 | 100 km² | 3 miliardy | 30 000 | 1 000 obyv./km² |
| Region B | 300 000 | 1 900 km² | 3 miliardy | 10 000 | 157,89 obyv./km² |
| Celý stát | 400 000 | 2 000 km² | 6 miliard | 15 000 | 200 obyv./km² |

Ověř přepnutí obou map mezi státem a jeho regiony. A patří přesně na dolní hranici nejvyššího pásma hustoty. Při výběru režimu oba regiony zobrazují jediný státní profil. Při výběru hustoty se obnoví regionální úroveň. Pokud nezaměstnanost regionu B klesne z 8 % na 6 %, mapa změn ukáže −2 procentní body. Když chybí jeho předchozí hodnota, aktuálních 6 % zůstane viditelných v mapě hodnot, změna bude nedostupná.

### Terén, povodeň a postup mezi regiony

V umělém scénáři sousedí region A s regiony B a C. Vazba A–B vede nížinou, A–C má členitý horský terén. Při stejných ostatních podmínkách nastav pro test běžné dostupnosti 1 a 0,6. V oddělených bězích použij základní přírůstek postupu 10 bodů za období.

| Stav | Běžná dostupnost | Dočasný faktor | Změna postupu za období |
|---|---:|---:|---:|
| A–B, běžný stav | 1,0 | 1,0 | +10 bodů |
| A–C, běžný stav | 0,6 | 1,0 | +6 bodů |
| A–C, dočasné omezení při povodni | 0,6 | 0,5 | +3 body |
| A–C, po odeznění povodně bez trvalých škod | 0,6 | 1,0 | +6 bodů |
| A–C, platné příměří | 0,6 | 1,0 | 0 bodů |

Při počátečním postupu 20 bodů na A–C dávají čtyři po sobě jdoucí uvedené stavy této vazby 26, 29, 35 a 35 bodů. Změna se nesmí přenést na A–B. Pokud už je běžná nákladní kapacita A–C změřena jako 800 jednotek za období, stejné dočasné omezení ji sníží na 400 a po odeznění se vrátí na 800. Koeficient 0,6 se do ní znovu nepromítne. Čísla slouží výhradně k ověření herní logiky.

### Dvě bitvy téže války během patnácti dní

Pro kontrolu použij smyšlené země Arvenie (A) a Lydie (B). Obě území před bitvou spravuje Lydie. Severní kraj a Údolí jsou dva různé regiony. V obou začíná S na nule. V následujícím testu podávej již spočtené hodnoty rozdílu D a dostupnosti, pro všechny aktivní dny nastav los na nulu. Tím lze ověřit každou změnu bez vlivu jiných modulů. Načti scénář `two_regions_15_days` z datové přílohy. Pole `closingScores` obsahuje poslední známý stav pro každý ze 15 dnů. U dříve uzavřené bitvy se tím nezakládá další aktivní den.

| Den v lednu 2000 | Severní kraj | S na konci období | Údolí |
|---|---|---:|---|
| 1.–3. | D = +32, dostupnost 1. Každý den +8. | +24 | D = +40, dostupnost 1. Po třech dnech +30. |
| 4.–5. | Povodeň sníží dostupnost na 0,5. Každý den +4. | +32 | Bez omezení, na konci pátého dne +50. |
| 6.–7. | Příměří platí od začátku šestého do konce sedmého dne jen v tomto kraji. Povodeň mezitím odezní. | +32 | Střet pokračuje. Sedmý den +70. |
| 8.–10. | Obě strany potvrdily pokračování. Po odchodu člena koalice se mění poměr účasti. D = −32, dostupnost 1. Každý den −8. | +8 | Desátý den +100, vítězství Arvenie. Správcem je na konci dne stále Lydie. |
| 11. | Vyrovnání. | 0 | Samostatně potvrzené převzetí správy Arvenií. Uznaná hranice se nemění. |
| 12. | Poprvé vede Lydie. | −8 | Beze změny, žádný další aktivní den. |
| 13.–14. | Třináctý den se potvrdí obrat při −16. Další den pokračuje stejný vývoj. | −24 | Výsledek i datum uzavření zůstávají stejné. |
| 15. | Účinná dohoda ukončí bitvu před denním výpočtem. Dosavadní správa zůstane. | −24 | Druhá bitva byla uzavřena už desátý den. |

**Očekávaný výsledek.** Severní kraj má 12 aktivních dní, dva dny příměří a den uzavření dohodou. Údolí má 10 aktivních dní, jedno vítězství a jeden pozdější převod správy. V obou regionech trvá původní mezinárodně uznaná příslušnost. Nezapisuj vítězství Lydie pouze podle záporného skóre. Válka zůstává otevřená do samostatného rozhodnutí. Dny počítej včetně prvního dne. Po uzavření se délka bitvy dál nezvyšuje.

| Samostatný test | Očekávaný výsledek |
|---|---|
| Skóre a vysvětlení | P = 75 a 25, R = 70 a 30, M = U = 50 na obou stranách. Vychází V = 66 a 34, D = 32 a při ξ = 0 základ +8. Při dostupnosti 0,5 je skutečný přírůstek +4. Výměna stran a znaménka losu zrcadlí výsledek. |
| Pat a návrat pohybu | Ze stavu 0 proveď sedm aktivních změn +1,5, −1,5, +1,5, −1,5, +1,5, −1,5 a 0. Sedmý den ohlas pat jednou. Osmý den změna +6 pat ukončí. Příměří po šestém dni v samostatném běhu přeruší počítání. |
| Krajní stavy | Pro D = 4 a ξ = 0 zůstane S stejné. Při D = 4 a ξ = 2 je základ +1,5. Při S = −98, D = −32, ξ = 0 a dostupnosti 1 započti jen −2 a bitvu uzavři. Při účinné dohodě téhož rána zachovej −98 bez losu. |
| Sdílená účast | Při dostupných 900 osobách a požadavcích 800 a 400 připadne 600 a 300. Obrácení pořadí ani druhé načtení dne nezmění součet. Chybějící informace neznamená nulovou účast. |
| Souběh správ | Dvě války přinesou v jednom dni dva neslučitelné požadavky na stejný kraj. V obou pořadích vznikne sporná kontrola bez dvojího převodu regionu. Ověř i jednoznačný případ s následnou dohodou. |
| Sdílený dopad | Z jedné události odejde z kraje 1 200 lidí, z toho 900 do jiného domácího regionu a 300 za hranice. Dvě související bitvy odkazují na totožné ID. Domácí populace se sníží o 300, světová zůstane stejná. Po návratu 200 osob ze zahraničí zbývá mimo domov 1 000. |
| Obnova a rychlost | Ulož po 6. a 12. dni. Obnova zachová příměří i rozpracované potvrzení obratu. Při stejných testovacích vstupech musí denní krok, rychlý běh a CLI ukázat stejných 15 řádků historie. Nový náhodný běh shodný být nemusí. |

### Výpadek energie

V kontrolním scénáři má průmyslový region na začátku měsíce 20 jednotek energie ve skladu, vlastní výrobu 40 a obvyklý dovoz 60. Poptávka je 100, z toho 40 připadá přednostně na základní spotřebu obyvatel. Průmysl potřebuje 60. Na tři měsíce sniž dovoz na 30. Pro izolovaný početní test použij pevné vstupy bez dalších šoků, náhradních dodavatelů, cenové reakce poptávky a automatických zásahů vlády. Ve srovnávacím běhu dodávky pokračují.

| Měsíc | Počáteční sklad | Výroba + dovoz | Základní spotřeba | Průmysl | Konečný sklad | Pokrytí potřeb průmyslu |
|---|---:|---:|---:|---:|---:|---:|
| Běžný měsíc | 20 | 100 | 40 | 60 | 20 | 100 % |
| Výpadek 1 | 20 | 70 | 40 | 50 | 0 | 83,3 % |
| Výpadek 2 | 0 | 70 | 40 | 30 | 0 | 50 % |
| Výpadek 3 | 0 | 70 | 40 | 30 | 0 | 50 % |
| Obnovení | 0 | 100 | 40 | 60 | 0 | 100 % |

Testuj přesné hodnoty tabulky. Při jednom nutném vstupu, lineární technologii a jinak dostatečné kapacitě bude výroba nejvýše na uvedeném podílu. Sklad se po obnovení nenaplní bez přebytku. Ve druhém testu zapni reakce trhu a vlády. Porovnej průmyslový region s regionem zaměřeným na služby. Sleduj mzdy, nezaměstnanost, výběr daní, spokojenost a podporu stran. Změna výsledku voleb je možná, nesmí být předem vynucená.

### Kontrolní scénář · Závislost na jednom partnerovi

Stát A dováží 80 ze 100 jednotek potřebného dovozu plynu od B. Pro B představuje tato dodávka 80 z 800 jednotek vývozu. Ukaž 80% podíl na dovozu A a 10% podíl na vývozu B. Při výpadku 30 jednotek dodá C navíc 12 a A uvolní 10 ze skladu. Zbývající nekrytá potřeba činí 8 jednotek. Zkontroluj pokles zásob A, volnou kapacitu C a příjmy B. O dopadu na důvěru rozhoduje důvod výpadku, smluvní podmínky a reakce B.

### Obchodní doprava, přístavy, letiště a armády na mapě

**Smíšená doprava.** V umělém světě vnitrozemský stát A dováží 1 000 tun stejné komodity ze státu B. Z toho 800 tun cestuje lodí do civilního přístavu státu C a následně po souši do A. Dalších 200 tun letí přímo z B do A. Na mapě ukaž jednu námořní, jednu návaznou pozemní a jednu leteckou vazbu. Vývoz B a dovoz A jsou každý 1 000 tun. C vykáže 800 tun tranzitu a případnou přepravní službu. Během fyzického přesunu nemá dojít k součtu 1 800 tun dovozu.

**Výpadek.** Před odesláním klesne kapacita námořní větve na 500 tun a leteckou lze zvýšit nejvýše na 250 tun. Pokud obě větve využijí celou kapacitu a dokončí přepravu v daném měsíci, A přijme 750 tun. Zbylých 250 čeká u zdroje. Na mapě uprav intenzitu obou toků a ukaž důvod změny. I při skrytí lodí zůstává skutečný dovoz 750 tun. Při pozdějším dodání zbytku bez dalších objednávek je celkový příjem za obě období 1 000 tun.

**Složení armády.** Testovací stát má 60 000 osob v pozemních silách včetně 35 000 příslušníků pěchoty, 15 000 v námořnictvu včetně 2 000 v ponorkové složce, 20 000 v letectvu a 5 000 ve společných službách. Celkem eviduj 100 000 aktivních osob. Rozděl je do tří regionálních souhrnů 50 000, 30 000 a 15 000 a ponech 5 000 bez regionálního přiřazení. Po změně prvních dvou souhrnů na 48 000 a 32 000 zůstává státní počet stejný. Historický pohled musí vrátit dřívější hodnoty. Samotné přepnutí státu na mapě nesmí rozdělit nezařazené osoby mezi regiony.

**Čitelnost a souběh vrstev.** Ukaž na téže mapě obchodní loď, nákladní letadlo, civilní i vojenský přístav, civilní i vojenské letiště a vojenské značky. Zahrň jeden společně využívaný uzel. Po přepnutí na mapu HDP na obyvatele zachovej výběr i filtry. Prověř pauzu, nejpomalejší a nejrychlejší běh, přechod přes ±180°, návrat z historie, malé displeje a režim bez pohybu. Při ukončení spojení musí ikona zmizet i po opětovném připojení klienta.

### Ekonomické kontrolní scénáře

Všechny ceny, množství a sazby v této sadě jsou umělá testovací data. Jednotlivé případy spouštěj nejdříve izolovaně. Poté zapni vzájemné reakce odvětví a ověř, že další vývoj má dohledatelné příčiny.

| Situace | Vstupy | Očekávaný výsledek |
|---|---|---|
| HDP dvěma způsoby | Producent vyrobí vstup za 40 bez mezispotřeby. Zpracovatel ho celý použije a vyrobí za 100. Čisté daně z produktů jsou 10. Finální produkt se prodá za 110 bez dovozu a změny zásob. | Přidaná hodnota je 40 + 60. HDP je 110 stejně jako konečná spotřeba. Součet obratů 140 není HDP. |
| Dovoz a sklad | Dovoz vstupu 30, domácí výrobce z něj vyrobí za 100. Spotřeba 80, přírůstek zásob 20, žádné daně ani vývoz. | HDP je 70 oběma způsoby. Při prodeji zásoby za původních 20 příští měsíc bez nové výroby se spotřeba 20 a změna zásob −20 vyruší. |
| Omezená výroba | Plán 120 kusů, kapacita 110, práce na 100 kusů a 160 jednotek vstupu při spotřebě dvou na kus. | Vyrobí se 80 kusů. Při zdvojnásobení dostupného vstupu výrobu omezí práce na 100 kusů. Spotřebuje se 200 z 320 jednotek. |
| Cenový tlak | Poptávka 100, nabídka 80, jednotkové náklady vzrostly o 10 %. Výchozí cena 100. | Při ukázkovém pravidle vzroste příští cena o 7 % na 107. Při závazném stropu 100 a nezměněné poptávce i nabídce chybí 20 jednotek. |
| Kupní síla | Potraviny mají váhu 40 % a zdraží o 20 %. Zbytek koše s váhou 60 % zdraží o 5 %. Příjem stoupne o 5 %. | Index vzroste ze 100 na 111. Reálný příjem se změní o přibližně −5,41 %. |
| Výběr daně | Základ 1 000, sazba 20 %, výběr 90 %. Poté základ 850, sazba 22 %, výběr zůstane stejný. | Inkaso klesne ze 180 na 168,30. Základ je v tomto izolovaném účetním testu zadán. Reakci na sazbu ověř samostatně dynamickým testem Lafferovy křivky. |
| Rozpočet a dluh | Příjmy 100, výdaje bez úroků 108, úroky 4, bez úrokových příjmů. Splatná jistina 20, nová půjčka 29, čerpání hotovosti 3. Počáteční dluh 200. | Primární saldo −8, celkové −12. Na splátky a schodek je třeba 32. Dluh na konci je 209, hotovost klesne o 3. |
| Úvěrová ztráta | Aktiva 1 000, závazky 920, vlastní kapitál 80. Nezajištěný odpis 30 dosud bez opravné položky, beze změny závazků. | Aktiva 970 a kapitál 50. Nesnižuj současně vklady o tutéž ztrátu. |
| Kurz a zahraniční účty | Dovozní cena 10 v cizí měně, kurz vzroste z 20 na 25 domácích jednotek. Zahraniční jistina činí 100 v cizí měně. | Cena bez cla a dopravy stoupne z 200 na 250. Domácí hodnota jistiny vzroste z 2 000 na 2 500 bez nové půjčky. |
| Běžný účet | Vývoz 80, dovoz 100, čisté prvotní důchody −5, čisté běžné transfery +10. Ostatní kapitálové převody jsou nulové. | Schodek 15 uhradí čistý příliv financování 9 a čerpání rezerv 6. Ve zjednodušeném přehledu zdrojů financování je zbytek nula. |

**Společný scénář na 24 měsíců.** Ve dvou stejných malých světech spusť výpadek energie podle oddílu 5. Jeden stát má v první větvi dostatečné zásoby a závaznou náhradní smlouvu, ve druhé omezenou rezervu a dražší dostupné financování. Zaznamenej obě změny předpokladů. Pro oddělení jejich vlivu zopakuj běhy i se změnou jediné podmínky. Porovnej křivky dostupnosti, produkce, cen, zaměstnanosti, výběru daní, dluhu a podpory vlády. Při stejných objemech a vyšších cenách se nesmí vykázat růst reálné produkce. Nevyžaduj předem stanovený výsledek voleb.

**Další dvě kontroly pro M5.** Při dluhu 100 úročeném 3 % a refinancování jedné pětiny za 8 % stoupne průměrný roční úrok na 4 %. Při obchodním omezení ztratí vývozce ze 100 jednotek odbyt pro 40. Třetí země převezme 25, zbývajících 15 musí odpovídat změně skladu, ztrátě nebo omezení výroby.

### Diplomacie a jaderné odstrašení

Použij fiktivní státy A, B a C. A a B řeší týž spor. Ve druhém běhu existuje výslovná záruka C vůči B. Vše ostatní, včetně hospodářské situace, preferencí a vstupního losu, ponech stejné.

1. U věrohodné záruky musí vysvětlení rozhodnutí A zachytit změnu vnímaného rizika a hodnocení jednání. Výsledek může být v obou případech stejný. B se nepřepíše do kategorie států s vlastním odstrašením. Síla a připravenost armády se pouhou zárukou nezmění.
2. Při ukončení záruky ověř změnu od dne účinnosti, zachování starších zpráv a samostatné posouzení zbývajících smluv. Nedostatek podkladů se na mapě nesmí změnit na potvrzenou nepřítomnost.
3. Po úspěšném zprostředkování může klesat riziková přirážka a postupně se obnovovat investiční aktivita. Již vzniklé náklady jednání nevracej. Ověř, že kritické napětí samo nevyvolá humanitární katastrofu.
4. V izolovaném scénáři dlouhodobé humanitární krize ověř jediné započtení vysídlení, výpadku služeb a výdajů na obnovu. Obnovení hry nesmí zdvojit původní událost. V katalogu zásahů se neobjeví možnost vyvolat jadernou katastrofu.
5. U dvou zemí s veřejným závazkem ověř zachování, přezkum, potvrzení, odvolání a možnost porušení. Porovnej změnu režimu s běžnou výměnou kabinetu. Obnovení hry po odvolání nesmí závazek vrátit. Ověř také třetí stát, který v průběhu simulace závazek přijal.
6. Při úplném zachycení musí zůstat regiony bez následků. Po částečném zachycení porovnej účinky s počtem nezachycených hlavic. Ověř účtování skladů a nákladu na cestě včetně útoku v zahraničí, staršího uložení a souběžných ztrát.
7. Při opakovaném zásahu téhož skladu v jednom dni ověř jediný odpis a nezměněný stav ostatních regionů. Sleduj přístup k zásobám při okupaci a po návratu území. Po načtení uložené hry musí souhlasit počet hlavic v každém regionu a celostátní součty.

### Lafferova křivka, další ekonomické vztahy, měny a cestovní ruch

**Povinný test reakce daňového základu.** Použij výchozí měsíční základ 1 000 milionů měnových jednotek, proporcionální daň 30 %, skutečný výběr 90 % předpisu a výchozí inkaso 270 milionů. Zvyš sazbu na 40 %. Při nezměněném základu by inkaso bylo 360 milionů. Pro izolovaný výpočet ponech stejné všechny ostatní vlivy a nastav měsíční přizpůsobení λ = 0,10. Uvedené částky jsou měsíční inkaso v příslušném okamžiku, nikoliv kumulované výnosy.

| Citlivost ε | 1. měsíc | 12. měsíc | 36. měsíc | Po úplném přizpůsobení |
|---|---:|---:|---:|---:|
| 0 · základ se nemění | 360,00 | 360,00 | 360,00 | 360,00 |
| 1 · střední reakce v tomto testu | 354,86 | 323,10 | 309,73 | 308,57 |
| 2 · silná reakce v tomto testu | 350,45 | 291,46 | 266,64 | 264,49 |

Hodnoty testu vycházejí z `B_n = B_cíl + (B_ref − B_cíl) × (1 − λ)^n`. Ve třetím scénáři je v prvním roce inkaso za dvanáctý měsíc vyšší než původních 270, ale ve třetím roce už je nižší. Pro kontrolu jedné proporcionální daně načti scénář `tax_response` z datové přílohy. Řádky výsledků páruj podle citlivosti, sloupce podle měsíců a ustálenou hodnotu ověř zvlášť. V aplikaci používej výpočetní pravidla v C#, klient pouze zobrazuje výsledky. Pro samostatnou ustálenou křivku s konstantním výběrem a ε > 0 vychází matematické maximum při `t = 1 / (1 + ε)`. U ε = 1 tedy 50 %, u ε = 2 přibližně 33,33 %. Tento výsledek je test jednoduchého vzorce. V propojeném modelu hledání maxima vychází z porovnaných scénářů, nikoli z tohoto kontrolního výpočtu. Ověř také nulovou sazbu, neměnnou sazbu, pokles sazby, nulový základ a křivku bez vnitřního maxima. Testovací hodnoty ε nejsou empirické odhady pro konkrétní země.

| Kontrolní scénář | Očekávaný výsledek |
|---|---|
| Nepřímá daň | Při ceně bez daně 100, sazbě 20 % a plném přenosu je cena 120. Pokud se prodá 80 kusů, předpis DPH činí 1 600. Při výpočtu ze spotřebitelské ceny použij 120 × 20/120 na kus. |
| Komparativní výhoda | A za stejnou jednotku práce vyrobí 12 jednotek jídla nebo 6 strojů, B vyrobí 4 jednotky jídla nebo 4 stroje. V A stojí jeden stroj 2 jednotky jídla, v B jednu. I při vyšší absolutní produktivitě A v obou položkách je relativní výhoda A v produkci jídla a B ve strojích. |
| Produktivita a kapitál | Při α = 0,5, stejné technologii a práci je přírůstek potenciálu při růstu kapitálu ze 100 na 200 větší než při růstu z 200 na 300. Nedostatek energie může skutečnou produkci udržet pod oběma hodnotami. |
| Fisherův vztah a rozhodnutí o sazbě | Při sazbě 6 % a očekávané inflaci 4 % je reálná sazba přibližně 1,92 %. V samostatném testu nastav neutrální reálnou sazbu 1 %, očekávanou inflaci 4 %, cíl 2 %, mezeru −2 % a koeficienty a = b = 0,5. Taylorův cíl je 5 % před vyhlazením. |
| Samostatné měny | A má kurz 20, B kurz 5. Částka 100 v B má hodnotu 400 v A. Změna sazby A nesmí přímo přepsat sazbu B. Při novém kurzu A = 25 má stejná částka z B hodnotu 500 v A. Samotným přeceněním nevznikla žádná dodatečná produkce. |
| Měnová unie | A a B v unii mají jednu sazbu. Při společném základu cenových indexů, vahách spotřeby 75 % a 25 % a inflaci 2 % a 6 % je v testu inflace unie 3 %. Každý člen vykáže vlastní místní inflaci. Třetí stát s navázaným kurzem zůstane mimo unii. |
| Změna měny | Při směně 10 starých jednotek za 1 novou převeď cenu 50 na 5, mzdu 20 000 na 2 000 a domácí dluh 90 000 na 9 000. Ověř zachování kupní síly a reálného HDP, nulovou mechanickou inflaci a neměnnou cizoměnovou jistinu. |
| Technologie | F = 100, dostupné znalosti 80, používaná úroveň 60. Zavedení 10 % zbývající mezery měsíčně dává 62 a poté 63,8. Při stejné výchozí úrovni a nulové schopnosti zavádění zůstane 60. Samotný růst hranice ze 100 na 105 nezvýší používanou úroveň. |
| Cestovní ruch | Při 100 lůžkách a 30 provozních dnech je dostupných 3 000 lůžkonocí. Zájem o 1 200 pobytů po třech nocích dovolí nejvýše 1 000 takových cest. Při 600 zahraničních a 400 domácích návštěvnících a útratě 100 za noc jsou tržby 300 000, z toho zahraniční 180 000 a domácí 120 000. V tomto příkladu se celé výdaje týkají místních služeb. |
| Turistický kurzový šok | Při výdajích v cíli 1 000, kurzu cíle 20 a kurzu původu 5 stojí pobyt 250 v měně původu. Když kurz cíle vzroste na 25, cena klesne na 200. Souběžné místní zdražení pobytu na 1 250 ji vrátí na 250. Počet přijatých návštěvníků stále omezuje kapacita. |

**Zkouška přes více modulů.** Ve dvou kopiích stejného státu se silnou turistickou sezonou změň pouze DPH na ubytování. Odděl cenu pro návštěvníka, marži, obsazenost, inkaso DPH, daň ze zisku, saldo služeb a dopad na místní mzdy. Porovnej dostupnou a plně obsazenou kapacitu. Poté v samostatné dvojici scénářů změň měnovou politiku a přidej časově odložené zavedení nových postupů. Ověř návaznost účtů a vysvětlení ve zprávách. Nepředepisuj vítěznou politiku.

### Základní rovnice

- Konečná populace = počáteční populace + narození − úmrtí + přistěhování − vystěhování. Vnitrostátní migrace se v součtu vyruší. Při změně hranic vykaž zvlášť převod území.
- Konečný sklad = počáteční sklad + výroba + přijaté dodávky − odeslané dodávky − spotřeba − ztráty. Objem na cestě veď jen na vazbě. Vnitrostátní doprava sama nevytváří produkci.
- Rozpočtové saldo = příjmy − výdaje včetně úroků. Vysvětli financování schodku, změnu rezerv a dluhu. Přesuny mezi rozpočty uvnitř státu při konsolidaci vyluč.
- Nezaměstnanost važ pracovní silou, volební účast oprávněnými voliči, výnos na hektar sklizenou plochou a spokojenost populací. Pokud chybí jmenovatel nebo je nulový, uveď nedostupný výsledek. Zaokrouhluj až při zobrazení.

## 6. Technická architektura

**Výchozí architektura** · Jeden proces ASP.NET Core 11 pro simulaci, API i doručování klienta. V prohlížeči běží Vue 3, TypeScript a MapLibre GL JS. Výpočet celého světa běží na serveru, který lze spustit i na vlastním počítači. Logika simulace je čistá knihovna C# spustitelná také z konzole. Uživatel tak může sledovat svět z běžného prohlížeče a vývojář rychle provádět dávkové testy.

### 6.1 Hranice systému a směr závislostí

Zvol **modulární monolit**. V první verzi stačí jeden nasaditelný server, jeden webový klient a lokální databáze. Konzolový nástroj používá stejné jádro. V pozdější hostované verzi přibudou přihlášení a účty. Už od M0 odděl vstupní příkazy, potvrzené změny a data pro zobrazení. Díky tomu půjde přidat zásah hráče stejnou cestou jako jiné vnější rozhodnutí, aniž by webové rozhraní dostalo přístup k zápisu do světa.

```mermaid
flowchart TD
    Client["Vue, mapa a panely"] -->|HTTP| Server["ASP.NET Core 11"]
    Server -->|dotazy| Read["Přehledy a historie"]
    Server -->|příkazy| App["Aplikační vrstva"]
    Cli["Konzolový nástroj"] --> App
    App -->|od M7| Account["Účty a oprávnění"]
    App -->|od M8| Credit["Kredity a rezervace"]
    App --> Inbox["Uložené příkazy"]
    Inbox --> Runner["Řízení jednoho běhu"]
    Runner --> Engine["Simulační moduly v C#"]
    Engine -->|návrh změn| Commit["Potvrzení kroku"]
    Commit --> Store[("Stav, historie a výsledky")]
    Store --> Read
    Read -->|HTTP| Client
    Store --> Push["SignalR po potvrzení"]
    Push --> Client
    Import["Import scénáře"] --> Bundle["Data, dlaždice a vlajky"]
    Bundle --> Runner
    Bundle --> Client
```

Schéma zachycuje tok dat. Uložené příkazy, výsledky, rezervace a změny světa mají v hostované verzi společný soubor SQLite a jednotný koordinátor zápisů. Na obrázku jsou oddělené podle odpovědnosti. Bloky nevyžadují samostatné servery.

| Část | Odpovědnost |
|---|---|
| `WorldSim.Core` | Doménové typy, jednotky, kalendář simulace, kontrakty příkazů a událostí, kontrola invariantů. Žádná závislost na UI, databázi, účtu, frameworku ani systémových hodinách. |
| `WorldSim.Simulation` | Plánovač jednoho herního dne a pravidla jednotlivých oblastí. Závisí na Core. Přijímá stav, příkazy a zdroj náhody. Vrací návrh změn, událostí a výsledků příkazů. |
| `WorldSim.Application` | Vytvoření, pauza, rychlost, krok, uložení, větvení a obnova běhu. Řadí příkazy, volá Simulation a vymezuje transakce. Definuje potřebná rozhraní úložiště, čtení a oznamování změn. |
| `WorldSim.Data` | Adaptéry pro import, sestavení scénářů, načítání a ukládání stavu, migrace, snímky, historii a čtecí dotazy. Implementuje rozhraní aplikační vrstvy. Databázové modely zůstávají uvnitř adaptéru. |
| `WorldSim.Server` | Sestavení závislostí, ASP.NET Core, HTTP, SignalR, doručování webu a mapových souborů, hostovaný pracovní proces a diagnostika. Endpointy převádějí vstup na příkaz nebo dotaz. |
| `WorldSim.Cli` | Import, ověření dat, simulace určeného počtu dní bez čekání na reálný čas, profilování a porovnání běhů. Používá stejné doménové výpočty jako server. |
| `web` | Vue 3 a TypeScript. Mapa, ovládání času, panel státu a kraje, statistiky, časová osa a zprávy. Od M7 obrazovka účtu, od M8 katalog zásahů. |
| `Accounts`, `Credits`, `Interventions` | Od M7 a M8 samostatné moduly hostované aplikace. Spravují identitu, oprávnění, denní příděl, nabídku a vyúčtování. Jádro dostane pouze schválený herní příkaz bez hesla, zůstatku nebo e-mailu. |
| `tests` | Doménové testy, testy architektury, úložišť, souběhu, API, prohlížeče, obnovy a výkonu. Sdílené malé scénáře pro CLI i web. |

Při sestavení hlídej povolené reference. Simulation odkazuje pouze na Core, Application na Core a Simulation, Data na aplikační a doménové kontrakty. Server a CLI sestavují konkrétní implementace. Aplikační služba pracuje s rozhraním úložiště a provozní implementaci dostane při sestavení aplikace. Web sdílí smlouvu HTTP a zpráv, nikdy serializovanou podobu interního objektu světa.

### 6.2 Od historických dat ke spuštěnému světu

1. **Příprava mimo simulaci.** CLI načte verzované zdroje, sjednotí časové intervaly, hranice, jednotky a identifikátory. Vytvoří vstupní balíček s manifestem, výchozími hodnotami, vazbami, pravidly, katalogem událostí, odkazy na mapové dlaždice a vlajky, kontrolními součty a zprávou o chybějících datech. Zdroje ani jejich aktualizace nesmí během rozehrané simulace měnit minulost.
2. **Nový běh.** Aplikační vrstva zkontroluje kompatibilitu balíčku a pravidel. Přidělí `RunId`, výchozí `BranchId`, vlastní náhodný stav a první revizi. Založí výchozí snímek, přehled pro mapu a deník příkazů. Velké neměnné soubory lze sdílet mezi běhy podle verze.
3. **Obnovení.** Ověř integritu posledního potvrzeného snímku. Doplň potvrzené změny, pořadová čísla, kalendář, čekající události, fázi časovače a stav náhody. Porovnej výslednou revizi s uloženou hlavičkou běhu. Pokud kontrola selže, zkus předchozí platný snímek a ucelenou řadu změn. Herní změny již vyúčtovaných operací obnov z deníku, bez nového účtování. Při mezeře běh zastav s diagnostikou.
4. **Provoz.** Každá aktivní větev má právě jednoho vlastníka zápisu. `BackgroundService` obsluhuje aktivní běhy. Jednotlivé běhy lze plánovat nezávisle s omezeným počtem souběžných úloh. Klienti sdílejí jednu potvrzenou verzi světa. Otevření druhého okna nespustí další časovač.
5. **Zastavení.** Dokonči rozpracovaný atomický zápis, ulož poslední potvrzenou revizi a zbytek rozběhnutého dne. Při obnově nepočítej dobu vypnutého procesu jako odehraný čas. Rozlišení mezi odpojením uživatele a zastavením serveru popisuje oddíl 10.

### 6.3 Tři oddělené zdroje času

| Čas | Co řídí | Pravidlo |
|---|---|---|
| Herní kalendář | Volby, sklizeň, měsíční uzávěrky, délku účinku a historii | Použij `DateOnly` a skutečnou délku měsíců i přestupných roků. Stav dne D přejde po jednom dokončeném kroku na začátek D + 1. |
| Uplynulá doba běhu | Kolik herních kroků má server zpracovat | Měř ji přes `TimeProvider.GetTimestamp()` a `GetElapsedTime()`. Změna systémového data ani časového pásma nesmí poskočit simulací. |
| Skutečný čas účtu | Denní kredity, vypršení rezervací, provozní omezení a audit | Používej důvěryhodný serverový okamžik v UTC. Datum přídělu odvoď v jednom nastaveném časovém pásmu. Nezávisí na rychlosti, datu hry ani hodinách prohlížeče. |

**Nejpomalejší běžící rychlost je přesně jeden herní den za 60 skutečných sekund.** Pauza stojí mimo stupnici. Pro snadný přechod k dřívějším rychlostem navrhuje zadání i mezistupeň jednoho dne za deset sekund. Po založení lokálního světa začni v pauze, první spuštění použije nejpomalejší rychlost. Uživatel může přepnout přímo na libovolnou vyšší rychlost.

| Text ovladače | Herních dní za skutečnou minutu | Čas na 30 herních dní při splnění cíle |
|---|---:|---:|
| 1 den / min | 1 | 30 minut |
| 1 den / 10 s | 6 | 5 minut |
| 1 den / s | 60 | 30 sekund |
| 7 dní / s | 420 | přibližně 4,29 sekundy |
| 30 dní / s | 1 800 | 1 sekunda |
| 90 dní / s | 5 400 | přibližně 0,33 sekundy |

**Výpočet tempa.** Ukládej rychlost v celých herních dnech za reálnou minutu. Za každý aktivní úsek přičti do akumulátoru `uplynulé tiky TimeSpan × počet dní za minutu`. Na celý herní den připadá `TimeSpan.TicksPerMinute` jednotek akumulátoru. Použij celočíselnou aritmetiku s dostatečným rozsahem, například `Int128` pro mezivýsledek. Odečti jeden práh za každý úspěšně potvrzený den. Uchovávej zbytek včetně zlomku dne. Pokud čas převádíš ze zdroje s jinou frekvencí, použij celkový rozdíl od začátku úseku a přičítej jen nově přibylou část. Vyhneš se součtu chyb zaokrouhlení krátkých intervalů.

- Při změně rychlosti nejprve zaúčtuj uplynulý úsek původní sazbou. Přechod po 30 sekundách nejpomalejšího režimu ponechá půl dne. Při rychlosti 1 den / s zbývá 0,5 sekundy do dalšího data.
- Při pauze zpracuj již splatné kroky před potvrzením zastavení a uchovej zlomek dne. Po dobu pauzy nic nepřičítej. Ruční krok v pauze posune přesně jeden den, zachová zlomek a zůstane v pauze. Přechod k prvnímu dni dalšího měsíce provede všechny mezilehlé kroky.
- Čekej do dalšího termínu nebo příchozího příkazu. Při nejpomalejším tempu musí jít ihned pozastavit běh, změnit rychlost či otevřít detail. Klient může zobrazení průběhu minuty plynule dopočítávat. Datum smí změnit až po potvrzení serverem.
- Při přetížení dokonči omezenou dávku splatných kroků, obsluž řídicí příkazy a pokračuj. Při trvalém přetížení omez další nabírání časového dluhu, zobraz nižší skutečné tempo a nevytvářej skok přes nezpracovaná data. Neagreguj několik kalendářních dní do jednoho pravděpodobnostního pokusu. Měření maximální propustnosti přes CLI běží bez časového omezení.

### 6.4 Cesta příkazu a zpracování jednoho dne

**Každý příkaz** nese identifikátor, cíl běhu a větve, druh, verzi schématu a kontrolovaný obsah. Server ověří přístup, přidělí pořadí v dané větvi a uloží přijatý příkaz. V paměti použij omezený `Channel<T>` pro probuzení pracovníka. Po pádu musí být možné znovu načíst nevyřízené příkazy z databáze. Při naplnění fronty obnov práci z trvalého seznamu. Před potvrzením přijetí může API odmítnout nový požadavek kvůli zatížení. Jednou přijatý příkaz nesmí zmizet.

1. **Uzavři vstupy.** Na začátku dne D zachyť poslední přijaté pořadí. Novější příkaz počká na další otevřený den. Řízení času a ukládání obsluhuj mezi kroky i v pauze. Zásah do světa se provede jen v otevřeném herním kroku.
2. **Připrav platné změny.** Vyber splatné účinky, konce časově omezených změn a schválené příkazy. Ověř existenci cíle, aktuální pravidla, konflikty a oprávnění. Vygeneruj výsledky přijetí nebo odmítnutí.
3. **Vyhodnoť pravidla.** V definovaném pořadí spusť potřebné denní, sezonní a uzávěrkové fáze. V rámci jedné fáze všechny moduly čtou stejný vstup. Výstupy předchozí fáze jsou viditelné po společném vypořádání. Každá změna má jediný odpovědný modul.
4. **Vyrovnej bilance.** Sjednoť protistrany obchodu, migraci, rozpočty, zásoby, přepravní kapacitu a překrývající se účinky. Potom odvoď statistiky a jejich vysvětlení. Rozhodnutí založená na uzavřeném období uplatni nejdříve v následujícím období, pokud pravidlo neurčuje konkrétní datum.
5. **Ověř a potvrď.** Zkontroluj invarianty. Do krátké transakce zapiš změny, události, výsledky příkazů, novou revizi, datum, obnovitelný stav náhody a oznámení k odeslání. Od M8 patří do stejné transakce vypořádání kreditů. Výpočetní návrh do té chvíle zůstává oddělený od publikovaného stavu.
6. **Zveřejni.** Po potvrzení změň aktuální pohled, aktualizuj čtecí přehledy a odešli změny. Při chybě před potvrzením zahoď návrh a obnov poslední platnou revizi. Při nejasném výsledku zápisu nejprve ověř revizi a ID příkazu v databázi. Selhání SignalR samo nesmí vrátit potvrzený herní krok.

| Modul | Data, za jejichž změnu odpovídá | Co předává dál |
|---|---|---|
| Kalendář a instituce | Platnosti pravidel, volby, funkce, zákony a vztahy správy | Mandáty a účinná pravidla pro další fáze |
| Krajina a události | Regionální omezení, průběh pohrom a obnova | Jednoznačné příčiny a změny dostupnosti či kapacit |
| Hospodářství a doprava | Výroba, kapitál, poptávka, obchod, přepravní toky a zásoby | Objem, ceny, přidaná hodnota, dodávky a daňové základy podle oddílu 4.2 |
| Výzkum a zavádění | Dokončený výzkum, hranice znalostí a regionální zavádění | Změny produktivity či úspor vstupů pro následující období |
| Cestovní ruch | Poptávka po cestách, přenocování, původ návštěvníků a využití kapacity | Objednávky pro služby a dopravu, podklady pro zahraniční účet. Vypořádání provádí hospodářství jen jednou. |
| Měna a bankovnictví | Měnová oblast, základní sazba, kurz, devizové rezervy a souhrnná rozvaha bankovního sektoru | Úvěrové podmínky, čisté financování a změny dostupnosti úvěrů |
| Veřejné finance | Skutečné příjmy, výdaje, dluh, rozpočtová hotovost a vnější rozpočtové změny | Krytí služeb a podklady pro další rozhodnutí |
| Obyvatelstvo a služby | Populace, migrace, zdraví, vzdělání, zaměstnanost a spokojenost | Uzavřené regionální ukazatele a změny potřeb |
| Kriminalita a veřejný život | Odhad výskytu, evidence, služební kapacita, neuzavřené věci, důvěra v policii, stížnosti, spory a jejich časová osa | Skutečné výpadky služeb, požadavky na pomoc, podklady pro finance, vlády, statistiky a soudní přehledy |
| Politika, vztahy a konflikty | Smlouvy, hlasování, vztahy, jaderné postavení a bezpečnostní záruky, stav konfliktů, regionální bitvy, potvrzení změn správy a institucionální kapacita | Návrhy rozhodnutí, požadavky na finance a správu území |
| Statistiky a zprávy | Odvozené hodnoty, porovnání a odkazy na příčiny | Neměnné podklady pro API, mapu, grafy a historii |

Každý modul popíše vstupy, výstupy, jednotky a termíny aktualizace. Pokud například konflikt zvýší potřebu výdajů, odešle požadavek financím. Pouze finance tuto částku odečtou. Protikladné požadavky na jeden zdroj vyřeš před zápisem, aby výsledek nezávisel na pořadí vláken.

### 6.5 Webový klient, dotazy a přenos změn

Ve Vue odděl stav relace, vybraného běhu, pohledu na mapu, otevřeného detailu a historie. Pro jednotlivé funkce vytvoř moduly `map`, `clock`, `territories`, `indicators`, `news` a `history`. Později přidej `account` a `interventions`. Sdílený klient HTTP generuj podle OpenAPI. Připojení SignalR spravuj jednou za otevřenou aplikaci. Opožděné odpovědi ze starého běhu nebo historického data nesmí přepsat nový výběr.

Pro verzi HTTP API použij například předponu `/api/v1`. V tabulce značí `{B}` cestu `/runs/{runId}/branches/{branchId}` za touto předponou. Konkrétní povolené operace vrací server spolu s přehledem. Čtení historie je dostupné i při souběžícím živém světě.

| Operace | Obsah |
|---|---|
| `GET /scenarios`, `POST /runs` | Dostupné scénáře a vytvoření běhu z konkrétní verze podle oprávnění. |
| `GET {B}/overview` | Datum, rychlost, fáze dne, revize, režim světa, povolené příkazy a odkazy na statická data. |
| `GET {B}/map`, `GET {B}/territories/{territoryId}` | Hodnoty a legenda pro vybraný ukazatel, úroveň a datum. Detail jednoho státu či ADM1 včetně vysvětlení. |
| `GET {B}/public-safety`, `GET {B}/civic-issues/{id}` | Stát nebo ADM1, období, kategorie, pokrytí, časový řez známých údajů, práce policie a soudů. Detail sporu vrací regionální průběh, závazky, jejich stav a odkazy na zaúčtované dopady. |
| `GET {B}/battles`, `GET {B}/battles/{id}`, `GET {B}/battles/{id}/history` | Seznam podle války, regionu, stavu a data, detail včetně důvodů a stránkovaný deník s odkazy na dopady. Při časovém řezu skryj tehdy neznámý výsledek, konečné ztráty i pozdější milníky. |
| `GET {B}/economy` | Výstupy ekonomiky včetně měny, měnové autority, daňových základů, využití technologií a cestovního ruchu. |
| `POST {B}/tax-comparisons`, `GET {B}/tax-comparisons/{id}` | Založení a přečtení odděleného porovnání sazeb. Ověř oprávnění, omez počet a délku výpočtů. Odpověď obsahuje verzi modelu, výchozí revizi, nejistotu a časový horizont. |
| `GET {B}/overlays` | Vybrané mapové překryvy, časově platné uzly, identifikátory spojení, souhrny obchodu a vojenské přítomnosti v dané revizi. |
| `GET {B}/series`, `GET {B}/events` | Omezený časový rozsah, série ukazatelů, filtry, stránkování a návaznost zpráv. |
| `POST {B}/commands`, `GET {B}/commands/{id}` | Oprávněné řízení času, ruční krok, uložení a stav operace. Kreditní zásahy mají vlastní vstup podle oddílu 10 a tento endpoint je nesmí obejít. |
| `POST {B}/branches` | Nová větev z potvrzené revize. Účet a jeho kreditní historie se nekopírují. |
| `/hubs/world` | Odběr potvrzených změn světa a soukromých výsledků příkazů pouze pro oprávněného příjemce. |

Úvodní přehled nese `runId`, `branchId`, `revision`, `simulationDate` a verzi kontraktu. Pro navazující přenos posílej rozsah `fromRevision` až `toRevision`. Při připojení vyžádej změny od poslední načtené revize. Duplicitní nebo starou zprávu zahoď. Při mezeře, změně větve nebo vypršení dostupné historie obnov přehled. Průběžné zbarvení mapy lze slučovat, jednotlivé výsledky příkazů a události zůstávají dostupné přes HTTP.

### 6.6 Úložiště, nasazení a provoz

| Data | Identita a životnost | Zásada ukládání |
|---|---|---|
| Scénář, hranice, terén a vlajky | Verze balíčku a hash souboru | Neměnné soubory pro více běhů. Při aktualizaci ponech verzi potřebnou pro starší hru. |
| Běh a větev | `RunId + BranchId`, poslední revize a odkaz na rodiče | Při zápisu ověř očekávanou revizi. Pro jednu větev je současně platný jen jeden vlastník zápisu. |
| Příkaz a jeho výsledek | Jedinečné ID a pořadí ve větvi | Odděl přijetí příkazu od jeho skutečného provedení. Při opakování vrať uložený výsledek. |
| Změny, události a snímky | Větev, revize, herní datum, verze formátu | Průběžné změny a pravidelné komprimované snímky. Zápis souboru dokonči a ověř před publikací odkazu. |
| Ukazatele a zprávy | Větev, území, druh, období a příčina | Index pro detail a druhý pro mapu jednoho okamžiku. Obnovitelné přehledy odděl od závazného záznamu světa. |
| Oznámení k odeslání | Jedinečné ID a potvrzená revize | Ulož se změnou do tabulky `Outbox`. Odesílej po potvrzení, při výpadku opakuj. Příjemce rozpozná duplicitu. |
| Účty a kredity od M7–M8 | Uživatelské ID, reálný den a ID operace | Samostatné tabulky mimo export a obnovu hry. U zásahu za kredity musí být dostupné ve stejné databázové transakci jako výsledek příkazu. |

**Lokální nasazení M0–M6.** Jeden proces obsluhuje web, API i pracovníka. SQLite v režimu WAL uchovává měnitelná data. Mapové dlaždice, vlajky a scénáře čti z místního adresáře. Aplikaci musí jít spustit bez externího účtu, centrálního přihlášení a síťových služeb. Pro testovací běhy odděl databáze a adresáře se snímky.

**Trvalá volba databáze M0–M8 a další verze.** Používej SQLite pro lokální i hostovanou aplikaci, identitu, oprávnění, účty, kredity, příkazy, simulační historii i analýzu uložených běhů. Pro nasazení se sdílenými účty používej jeden hlavní soubor na lokálním trvalém disku databázového hostitele. Všechny světy, ve kterých lze utrácet tentýž příděl, musí mít v tomto souboru údaje potřebné pro společné potvrzení kroku a útraty. Neměnné mapové balíčky, vlajky, exporty a velké komprimované snímky mohou zůstat v souborech. Závazná revize a potřebný deník změn zůstávají v SQLite.

**Hostované nasazení M7–M8.** ASP.NET Core za HTTPS obsluhuje identitu, HTTP, SignalR a pracovníka simulace v jednom procesu. M7 používá ovladače ASP.NET Core pro OAuth a `Microsoft.Data.Sqlite` pro účty, denní příděly a simulační zápisy. Tabulky účtů začínají na `account_`, tabulky kreditů na `credit_`. Nepředpokládej databázová schémata, automatické sloupce typu rowversion ani řádkové zámky.

#### 6.6.1 Jeden koordinovaný zápis, více čtenářů

- **Připojení.** Při inicializaci zapni a ověř `PRAGMA journal_mode=WAL`. Na každém spojení nastav a zkontroluj vynucení cizích klíčů. Pro zápisy použij `synchronous=FULL`, stanov konečný časový limit čekání a řízené opakování při obsazení. Zaznamenej skutečnou verzi nativní knihovny přes `sqlite_version()`. Ověř, že obsahuje opravu chyby WAL-reset popsanou v dokumentaci SQLite. Otestuj konfiguraci také po opětovném otevření spojení.
- **Koordinátor.** SQLite v režimu WAL připouští pro jeden databázový soubor v daný okamžik jeden zápis. Všechny aplikační zápisy včetně účtů, Identity a kreditů směruj přes společný koordinátor. Použij omezenou frontu s krátkými operacemi a spravedlivým střídáním běhů. Oddělený pracovník provádí databázovou práci mimo obsluhu webu. Změny revizí jednoho běhu zůstanou v pořadí. Při zatížení nesmějí rychlé simulace trvale blokovat přihlášení nebo vyúčtování.
- **Délka transakce.** Výpočet ekonomiky, přípravu mapy, kompresi, síťové volání i čekání na uživatele proveď mimo zápisový zámek. Pro krátkou operaci s kontrolou a následným zápisem použij neodloženou transakci, například `BeginTransaction(deferred: false)` v Microsoft.Data.Sqlite. Případné příkazy EF Core i přímé SQL musí používat stejné otevřené připojení a tutéž transakci. Ověř počet změněných řádků a před potvrzením zkontroluj revizi.
- **Zpracování dávek.** Ukládej jen změněné údaje, seskup příkazy uvnitř jedné transakce a opakovaně používej parametrizované dotazy. Pokud měření při 90 dnech za sekundu odhalí limit disku, můžeš dávkovat několik již vypočtených dní jedné větve se zachováním jednotlivých dat, revizí a událostí. Nezveřejňuj neuložený výsledek. Dávku ukonči před citlivým příkazem s kredity, požadavkem na uložení nebo změnou řízení času. Účinek zásahu s vyúčtováním potvrď společně.
- **Čtení.** Krátké samostatné čtecí transakce používej pro mapu a historii. Pro dlouhý export či porovnání mnoha běhů pracuj s konzistentní kopií vytvořenou přes SQLite Online Backup API. Dlouhé otevřené čtení živé databáze může bránit dokončení checkpointu. Mapu běžně obsluhuj z posledního potvrzeného přehledu v paměti.
- **Souběh.** Prostředky rezervuj jedinou podmíněnou změnou. Při kolizi revize nebo vyčerpání limitu vrať příslušný výsledek. Při `SQLITE_BUSY` použij omezené opakování s prodlevou a stejným ID operace. Při neplatném čtecím snímku zahaj novou transakci nad čerstvými daty. Pokud není jisté, zda zápis proběhl, nejprve vyhledej výsledek podle ID. Při zaplnění disku nepublikuj nové změny a bezpečně zastav dotčené běhy.

**Příklad rezervace** · V téže transakci nejprve rozpoznej opakovaný požadavek podle účtu a klíče operace. Cenu vždy převezmi z ověřeného katalogu na serveru. Pro denní účet použij podmíněný zápis.

```sql
UPDATE credit_day
SET reserved = reserved + @price, revision = revision + 1
WHERE account_id = @account AND credit_date = @day
  AND @price > 0
  AND granted - spent - reserved >= @price;
```

Pokračuj pouze při změně právě jednoho řádku. Poté ověř a rezervuj limity cíle, zapiš účetní pohyb, příkaz i jeho jedinečný klíč. Pokud jakákoli položka selže, vrať celou transakci. Při vyúčtování podmiň změnu stavem `Reserved`, ověř původní den přídělu, revizi světa a stále platné oprávnění. Přesun do utracených kreditů a účinek do světa musí sdílet jedno potvrzení. Nepoužívej samostatné soubory připojené přes ATTACH pro části vyžadující atomické potvrzení v režimu WAL.

#### 6.6.2 Datové typy, indexy a obnova

- Peníze ulož jako celá čísla v definovaném měřítku a s kódem měny, kredity jako celá čísla, sazby v bazických bodech nebo s jemnějším uvedeným měřítkem. V C# použij kontrolovanou aritmetiku s širšími mezivýsledky. Ověř rozsah i pro velké ekonomiky a inflaci. U indexů definuj přesnost a pravidlo zaokrouhlení. Pro provozní čas použij jednotnou UTC reprezentaci, pro denní příděl samostatný lokální kalendářní den a pro simulaci herní datum.
- Unikátní klíče vyžaduj pro účet a den, účet a klíč opakování, větev a pořadí příkazu, větev a revizi potvrzení. Doplň indexy pro splatné příkazy, neodeslaná oznámení, graf jednoho území a celou mapu jednoho období. Před přidáním dalších indexů ověř plán dotazu pomocí `EXPLAIN QUERY PLAN` a cenu zápisů.
- Sleduj čekání ve frontě, dobu transakcí, velikost WAL, stáří nejdelšího čtení, průběh checkpointu, volné místo a počet opakování zápisů. Mimo špičku ověř dokončení checkpointu. Nekopíruj za provozu pouze hlavní soubor databáze. Zálohu pořiď přes Online Backup API, přidej manifest souvisejících souborů a otestuj obnovu pomocí `integrity_check`, `foreign_key_check`, účetních součtů a návaznosti revizí.
- Před migrací vytvoř zálohu a spusť migrátor pouze jednou mimo aktivní zápisy. Po změně struktury prověř také vlastní indexy a omezení tabulek. Obnova jednotlivé hry zakládá novou větev. Obnovu celé služby po havárii řeš jako provozní zásah se společnou obnovou účtů, útrat i světa.

**Rozšíření provozu.** Nejprve optimalizuj dávky, indexy, četnost publikování, čtecí přehledy a dobu zápisů. Další procesy mohou počítat nezávislé návrhy nebo podávat statická data. Přístup k živému souboru zůstane na jednom hostiteli a přes jednoho vlastníka zápisu. Vzdálené uzly volají jeho API. Živou databázi v režimu WAL neumísťuj na sdílený síťový disk. Při převzetí běhu ověř číslo generace vlastníka a poslední revizi. Samostatné SQLite soubory používej pro izolované testy, archivní čtení nebo zcela nezávislé instalace. Pokud výkon nestačí, uveď naměřený počet aktivních světů, omez souběh či skutečné tempo a zachovej všechny kalendářní kroky.

**Provozní kontrola.** Sleduj dostupnost databáze a scénáře, dobu od posledního potvrzeného kroku aktivního světa, délku front, dobu uzávěrek, chyby obnovy, stáří neodeslaných zpráv a od M8 i nevypořádané rezervace. Pauzu a pomalé tempo zohledni při detekci zaseknutí. Propojuj diagnostiku pomocí ID požadavku, příkazu, větve a revize. Nepřenášej osobní údaje, přihlašovací tajemství ani tokeny do veřejných zpráv a logů. Zálohuj databázi spolu s manifestem potřebných souborů a pravidelně otestuj obnovu v odděleném prostředí.

### 6.7 Moderní technologie a jejich ověřování

**Výchozí volba k 6. 12. 2026** · Použij nejnovější stabilní a vzájemně kompatibilní vydání v rámci zvolené architektury. Verze níže představují ověřenou orientaci pro začátek. Při založení projektu zkontroluj aktuální opravná vydání, dolož kompatibilitu a zaznamenej skutečnou sestavu včetně závislostí. Udržuj shodu vývojového prostředí a CI pomocí global.json, spravovaných verzí NuGet, lock souborů a uvedené verze Node.js. Samotný build nesmí při každém spuštění nekontrolovaně vybrat jiné balíčky.

| Vrstva | Výchozí technologie | Jak ji využít |
|---|---|---|
| Backend | .NET 11, ASP.NET Core 11, C# 15 | Jedna modulární aplikace se samostatným simulačním jádrem. Použij výchozí jazyk pro net11.0, produkční sestavení bez přepínače preview. |
| Vývoj klienta | Vue 3.5.47, Vite 8.4.1 s Rolldownem, Node.js 26 LTS | Vue SFC, Composition API, přísné typy a oddělený stav výběru mapy od přijatých dat. Při pozdější dostupnosti stabilní novější verze ji prověř v CI. |
| Typová kontrola | TypeScript 7 pro kompatibilní části projektu | Před sjednocením toolchainu ověř vue-tsc, kontrolu šablon, editor a lint. Pokud některý nástroj vyžaduje starší API, izoluj kompatibilní verzi pro daný nástroj. Jedna úspěšná kompilace Vite nenahrazuje kontrolu typů šablon. |
| Rozhraní | ASP.NET Core OpenAPI, generovaný klient TypeScript, SignalR | HTTP pro úvodní pohled, historii a příkazy. SignalR pro průběžné změny. Pro zprávy SignalR drž vlastní verzované schéma s testy až do klienta. |
| Interaktivní mapa | MapLibre GL JS 6.21.0, WebGL 2, PMTiles | Geometrie zůstává v dlaždicích. Politické barvy a časové proměnné aktualizuj podle ID. Při nedostupnosti WebGL 2 zachovej vyhledávání, tabulky a dostupný zjednodušený přehled. |
| Rozsáhlé zobrazení dat | Web Worker, přenositelné ArrayBuffer a typovaná pole | Přípravu velkých vrstev a agregaci dlouhých řad přesuň mimo hlavní vlákno, pokud blokují odezvu. Do hluboké reaktivity Vue nevkládej kompletní svět ani instanci vykreslovače mapy. |
| Uložené běhy | SQLite v režimu WAL pro lokální i hostovaný provoz | Jeden koordinovaný zápis na databázi, krátké čtecí transakce, sledování velikosti WAL a doby checkpointu. Každá testovací varianta může mít samostatnou databázi. |
| Analýza více běhů | SQLite, CLI v C# a volitelný export do Parquet či CSV | Nad potvrzenými měsíčními daty vytvoř čtecí kopii SQLite. Velké porovnání spusť mimo živé transakce. Exportní soubory lze znovu vytvořit. |
| Diagnostika | OpenTelemetry pro .NET, BenchmarkDotNet a profilovací nástroje .NET | Sleduj cestu od příkazu přes uzávěrku a zveřejnění revize až po vykreslení klienta. Neodesílej do metrik neomezený počet kombinací ID regionů, událostí a běhů. |

**Ověření kompatibility** · Při změně sestavy klienta ověř typovou chybu uvnitř souboru .vue na izolovaném testu. Kontrola ji musí zachytit. Signál z backendu otestuj na velkém celočíselném ID, částce, chybějícím údaji, datu bez časové zóny a enumu přidaném novější verzí. U čísel přesahujících bezpečný rozsah JavaScriptu použij přesný smluvený převod, například řetězec. Simulační datum nesmí po změně časového pásma přeskočit o den.

#### Co ověřit měřením před nasazením

| Kandidát | Srovnávací zkouška | Rozhodnutí |
|---|---|---|
| MLT a MVT v PMTiles | Exportuj stejnou geometrii, hranice a atributy s totožnými úrovněmi detailu do obou formátů. Porovnej velikost, dobu dekódování, paměť, výběr malých území a přepnutí hranic. | Zvol formát s lepším celkovým výsledkem na počítači i mobilu. Kontrola správnosti má přednost před úsporou dat. |
| SignalR s MessagePack proti JSON | Porovnej shodné aktualizace při 200 státech a 4 000 regionech. Změř síťové bajty, CPU, čas přenosu do grafu a chování po ztrátě spojení. U MessagePack ověř i velikost písmen v názvech polí. | Binární režim zapni po prokázání přínosu a shodě kontraktů. JSON ponech pro diagnostiku. |
| WebGPU pro náročné vizualizace | Na samostatné vrstvě vyzkoušej velké množství migračních toků, hustotu obyvatel nebo časové porovnání. Ověř dostupnost adaptéru, limity zařízení, ztrátu kontextu a spotřebu paměti. | WebGPU zůstává volitelné. Politická mapa, běh simulace a výběr regionu musí fungovat i bez něj. Nezdvojuj výpočet simulace v prohlížeči. |
| Generování serializace při kompilaci a datově orientované výpočty v C# | Porovnej System.Text.Json source generation pro časté projekce. U měřených výpočetních úseků zkus souvislá pole, Span nebo vektorizaci, zejména u mnoha stejných přepočtů. | Změny ponech, pokud šetří čas či alokace a zachovávají přesnost, přehlednost a výsledky účetních testů. |

Nové API a předběžné verze ověřuj v oddělené experimentální větvi. U každého kandidáta přilož krátký výsledek, konkrétní hardware a doporučení pro nasazení. Přednost dostává změna, kterou lze pozorovat při posouvání mapy, sledování světa nebo porovnání více simulací. Při nulovém přínosu zachovej jednodušší cestu. Uživatel má mít možnost spustit běžný lokální svět bez dalších síťových služeb.

### 6.8 Závazný technologický základ a čistota kódu

**Backend je v C# na .NET 11 a ASP.NET Core 11.** Cílový framework všech vlastních backendových projektů, enginu, CLI, testů a benchmarků je `net11.0`. Při založení i úpravě existujícího řešení zkontroluj SDK, projektové soubory, CI a případné obrazy kontejnerů. Pokud SDK chybí, nainstaluj ho v rámci dostupných oprávnění, případně uveď konkrétní překážku instalace. Bez souhlasu neměň cílovou řadu .NET. Klient zůstává ve Vue 3 a TypeScriptu.

- V `global.json` uveď plné číslo ověřené stabilní verze SDK řady 11, například `11.0.100`, s pravidlem `rollForward: latestPatch` a `allowPrerelease: false`. Používej stejnou konfiguraci lokálně i v CI. Sdílené vlastnosti C# sjednoť v `Directory.Build.props`, verze přímých NuGet závislostí v `Directory.Packages.props`.
- U vlastního C# kódu zapni nullable reference types, analyzátory SDK, `AnalysisLevel` na `11.0-recommended`, kontrolu stylu při sestavení a varování jako chyby. Formát a pravidla pojmenování dej do `.editorconfig`. V klientu zapni přísný TypeScript, kontrolu typů a lint. Případnou výjimku omez na konkrétní pravidlo v nejmenším rozsahu a zdůvodni ji.
- Závislosti drž jednosměrné. Core nezná databázi, UI, ASP.NET ani SignalR. Simulation závisí na Core. Application řídí běhy a vymezuje transakce. Data převádí zdroje a uložené záznamy na doménová data přes jasné kontrakty. Server a CLI propojují konkrétní implementace. Přidej automatickou kontrolu zakázaných závislostí a cyklů.
- Organizuj simulaci podle oblastí, například Education, Transport a Healthcare. U každé určuj, kdo smí měnit který stav, jaké vstupy čte, kdy běží a jaké události vydává. Plánovač pouze řídí pořadí. Jedno pravidlo má jedinou implementaci společnou pro web i CLI. Uživatelské rozhraní formátuje hodnoty ze serveru.
- Pracuj s přesnými doménovými názvy, silně typovanými identifikátory a explicitními jednotkami. Odliš částku od sazby, procenta od procentních bodů, počty dojíždějících od objemu cest a stav k datu od toku za období. Parametry s významem pro model drž ve verzované konfiguraci s jednotkami, mezemi a výchozími hodnotami.
- Upřednostňuj malé soudržné funkce, skládání chování a explicitní předávání závislostí. Nevytvářej rozhraní bez skutečné hranice mezi moduly, univerzální základní třídy nebo vrstvy, které pouze přeposílají volání. Komentáře vysvětlují důvod, předpoklady modelu a výjimky. Odstraň mrtvý kód, kopie výpočtů, nedokončené náhrady a nepoužívané závislosti.
- Veškeré změny stavu jednoho běhu procházejí plánovačem. API vrací neměnné projekce s číslem revize. Odděl vstupní validaci, doménové chyby a selhání infrastruktury. Při delším importu, ukládání a přípravě přehledu respektuj zrušení operace a transakční hranice. Chybu zaznamenej s ID běhu, datem, modulem a ID události.
- Každá oprava logické chyby dostane regresní test. Každý nový modul musí mít test běžného případu, mezních hodnot, dopadu na sousední systém a uložení s obnovením. Veškeré změny formátu uložené hry mají číslo verze a test migrace nebo srozumitelné odmítnutí nekompatibilního souboru.

**Kontrola před předáním každé etapy** · Udržuj jeden skript pro lokální spuštění i CI. V čistém checkoutu obnov závislosti, sestav server i klienta, zkontroluj formát, spusť testy a přilož konkrétní výsledky. Přizpůsob názvy cest skutečnému řešení. Pro následující ukázku předpokládej jeden soubor řešení v kořeni a klientské skripty v adresáři web.

```sh
dotnet --version
dotnet restore
dotnet build -c Release --no-restore
dotnet format --verify-no-changes --no-restore
dotnet test -c Release --no-build
npm --prefix web ci
npm --prefix web run typecheck
npm --prefix web run lint
npm --prefix web run test:ci
npm --prefix web run build
```

Přidej také automatizovaný test v prohlížeči s výběrem regionu, změnou času, přepnutím mapové vrstvy a načtením staršího stavu. Pokud sestavení nebo některá z kontrol selže, zaznamenej příčinu a výslovně uveď, které další kontroly zatím neproběhly.

### 6.9 Optimalizace od první etapy

Nejdřív stanov výchozí výkon, potom profiluj a měř dopad změny. U složitější optimalizace zachovej čitelnou referenční implementaci v testech nebo početní příklad, který dokazuje stejné doménové chování při shodných vstupních událostech. Nezávislé simulace se dál smějí lišit. Rychlejší běh nesmí vynechávat výpočty, omezovat počet zemí nebo měnit pravděpodobnosti.

| Oblast | Doporučený postup | Co změřit |
|---|---|---|
| Simulační krok | Předpočítej neměnné vazby, odděl bloky často měněných číselných dat od popisů a souborů. Pracuj s aktivními událostmi a změněnými regiony. | Doba dne podle typu uzávěrky, čas modulů a alokované bajty na simulovaný den. |
| Demografie a služby | Jedno pole za území pro každý potřebný rozklad. Nekombinuj věk, vzdělání, profesi a náboženství do společné matice. | Počet záznamů a paměť při desetinásobném počtu obyvatel se stejným počtem území. |
| Doprava | Uchovávej jen významné vazby mezi regiony, měň jejich souhrnnou kapacitu a cenu. | Čas přepočtu při změně jedné vazby a při rozsáhlém omezení. |
| Obchod a diplomacie | Použij řídký graf a indexy podle sousedství, komodity, smlouvy a skutečných partnerů. Objevování nových vztahů vyhodnocuj periodicky. | Počet prozkoumaných dvojic proti počtu aktivních vztahů a čas měsíčního vypořádání. |
| Regionální bitvy | Procházej aktivní střety a právě splatné změny, sdílej regionální souhrny. Drž jen krátké okno pro pat a potvrzení obratu. | Na stejném světě porovnej 0, 20 a 200 aktivních bitev, přidej dlouhou uzavřenou historii a změř čas kroku, alokace a objem zápisu. |
| Databáze a historie | Zapisuj změny po dávkách v transakcích, indexuj podle běhu, data a entity. Pro čtení připrav stránkované projekce. Vyhni se databázovému dotazu pro každou položku seznamu. | Počet dotazů, doba zápisu, velikost historie za rok, čas ukládání a obnovy. |
| Síť a vykreslování | Slučuj změny pro klienta. Pomalý odběratel má omezenou frontu a může se znovu synchronizovat. Změny vizualizace lze sloučit, žádná věcná událost se nesmí ztratit v uložené historii. | Přenesené bajty za sekundu, stáří zobrazeného stavu, odezva detailu a plynulost při posunu mapy. |
| Vlajky a mapová data | Odkazuj na jednu kopii souboru podle hashe. Použij malé náhledy, odložené načítání a mezipaměť. Při časovém kroku neposílej stále stejné obrázky a geometrii. | První vykreslení, objem stažených dat a počet opakovaných požadavků při přepnutí období. |

V často prováděném kódu sleduj opakované procházení kolekcí, dočasné objekty, zbytečné kopie, převody na řetězce, serializaci a blokující I/O. O použití specializovaných struktur, poolů nebo paralelismu rozhodni podle měření. Nezakazuj plošně LINQ. Paralelně počítej nezávislé návrhy nad neměnným vstupem a sdílené kapacity vypořádej v jednom koordinovaném kroku. Použij omezený počet pracovníků a ověř, zda paralelní režim při reálné zátěži pomáhá.

### 6.10 Minimální datový model

| Záznam | Účel a omezení |
|---|---|
| `CountryState` | Státní kompetence, politické funkce, rozpočet a odkazy na vlastní regiony. Pokud stát nemá regiony, obsahuje přímo jeden soubor územních statistik. |
| `TerrainProfile` | Souhrn přiřazený k regionu, případně k nedělenému státu. Členitost, výškové rozpětí, podíly pokryvu, suchost, vodstvo, pobřeží a kvalita dat. Běžná dostupnost a aktivní omezení patří k příslušné vazbě. |
| `RegionState` | Stabilní ID, časově platná vazba přímo na stát a územní statistiky. Žádný odkaz na podřízené regiony. |
| `TerritoryMetrics` | Souhrnné stavy, toky a podíly. Každá veličina má jednotku, období, původ, pravidlo agregace a právě jeden modul odpovědný za zápis. |
| `SectorBalance`, `CommodityBalance` | Kapitál, produkce, mezispotřeba, práce a stavy zboží po aktivních odvětvích a územích. Částky a fyzické jednotky jsou samostatné. |
| `FiscalPeriod`, `TaxResponse`, `BankingBalance` | Předpis a inkaso podle daní, kalibrovaná zbytková pružnost a zpoždění, financování a bankovní rozvaha státu. |
| `Currency`, `CurrencyArea`, `MonetaryDecision` | Měna, časově platné členství v oblasti a jediný vlastník rozhodnutí o sazbě. Ukládej kurz, cíl, důvod, známá vstupní data a datum účinnosti. |
| `TechnologyState`, `TourismFlow` | Výzkum a nasazení po odvětvích. Měsíční souhrn pobytů, výdajů a kapacit mezi územími. Žádné jednotlivé pobyty. |
| `NuclearPolicy`, `SecurityAssurance` | Časově platný politický status s mírou jistoty, výchozí odhad zásob a výslovné vztahy mezi státy. |
| `WarheadInventory`, `WarheadStore` | Počty hlavic po regionech, stav kontroly, poslední škody a celostátní bilance. |
| `DepotReport` | Potvrzený přesun nebo výsledek obsazení skladu. Množství munice po druzích v tunách, hlavice v kusech. |
| `CountryRelation`, `RegionFlow` | Řídké vazby s existujícími konci. Pár má společnou identitu a údaje v potřebných směrech. |
| `MapHub`, `TradeFlowView` | Časově platná mapová značka a přehled skutečných obchodních toků podle způsobu dopravy. Geometrie a animace jsou oddělené od záznamů o uskutečněném obchodu. |
| `ArmedForcesSummary`, `RegionalPresence` | Stav složek a rozpočtů za stát, přítomnost v regionech a nepřiřazený zbytek. Údaje v mapě se odvozují ze stejných záznamů jako detail státu. |
| `CrimePeriod`, `JusticeCapacity` | Souhrny podle území, období a kategorie. Datum platnosti a zveřejnění, původ a kvalita údaje, kapacita a věkové skupiny otevřených věcí. |
| `CivicIssue`, `CivicEpisode`, `CivicCommitment` | Společné téma, dotčené území, časové intervaly, rozhodnutí, termíny a splnění. Společné následky přebírají ID události. |
| `BattleState`, `BattleParticipant` | Uvnitř válečné epizody eviduj ID regionu, dvojici stran, cíle, stav, převahu v setinách, počty dní, poslední potvrzené vedení a časově platné příspěvky členů. Vztah k předchozí bitvě je volitelný. |
| `BattleDay`, `BattleOutcome` | Denní vstupy, skutečná změna, důvod, stav, odkaz na společné dopady a závěrečný výsledek. Změna správy má samostatný záznam. Historie pracuje s původní verzí pravidel. |
| `WorldEvent`, `TerritoryImpact` | Jedna příčina a její časované dopady. Cíl dopadu smí být pouze stát nebo ADM1. Ulož identifikátor aplikované změny, aby opětovné doručení nic nezdvojilo. |
| `IndicatorSample`, `WorldSnapshot` | Časové řady a uložený běh včetně verze pravidel. V historii nevytvářej podrobnější objekty než v aktuálním stavu. |

**Plánovač** · Den je krok kalendáře. Denně obsluž schválené příkazy, splatné události, volby a mimořádná rozhodnutí. Měsíčně uzavři produkci, obchod, bilance, demografické toky, dostupnost služeb a statistiky. Poté připrav běžná rozhodnutí pro další období. Věkovou strukturu aktualizuj ročně se zachováním průběžných změn populace. Školní rok a zemědělská sezona se řídí místním kalendářem. Přeskočení měsíce v UI provede všechny splatné kroky v pořadí.

V každé fázi čti konzistentní vstupní stav, vyhodnoť požadavky, vyrovnej sdílené zdroje a teprve potom potvrď změny. Nikdo nesmí utratit stejný rozpočet nebo přidělit stejnou kapacitu dvakrát. Větší přiblížení mapy nikdy nezakládá simulační data.

### 6.11 Náhoda a odlišné běhy

- Každá nová simulace začne z historického scénáře s vlastním zdrojem náhody. Nepožaduj shodný průběh ani povinné rozdíly mezi dvěma spuštěními. Pevné vstupy či předem zadané losy lze použít pro izolované testy.
- Zákony, účetní identity, výsledky již proběhlých voleb a schválené závazky mají pevný význam. Nejistotu používej při vzniku událostí, účasti voličů, vývoji veřejných nálad, vyjednávání a volbě mezi politicky přípustnými alternativami. Nejprve ověř podmínky, poté vyhodnoť pravděpodobnost a výsledek.
- Příklad pro testovací koalici se dvěma přípustnými možnostmi. Při šanci dohody 65 % vede los 0,32 k dohodě a 0,81 k dalšímu vyjednávání. Pokud jednání zakazuje platné pravidlo, los se neprovádí. Do historie ulož důvody, šanci a přijaté rozhodnutí. Tato čísla jsou příklad testu.
- Pravděpodobnost vždy vztahuj k simulovanému období. Událost s měsíční šancí 10 % můžeš vyhodnotit jednou za měsíc nebo tutéž šanci rozdělit do denních kroků. Při konstantním riziku rozděleném do 30 dní použij denně `1 − (1 − 0,10)^(1/30)`, přibližně 0,351 %. Po uskutečnění jednorázové události další losy zruš. Zobrazení mapy, počet diváků ani rychlost vykreslování nesmějí přidávat příležitosti k losování.
- Související dopady odvozuj ze společné události. Jediný světový cenový šok má různý dopad na jednotlivé země podle závislosti na dovozu. Vyhni se nezávislému přelosování téže příčiny pro každý ukazatel.
- Peníze a počty osob eviduj v přesných jednotkách. Ošetři zaokrouhlování a přetečení. Při souběžném výpočtu zamez dvojímu přidělení téhož zdroje.

### 6.12 Mapa, API a ukládání

- Geometrii politické mapy přiřaď ke stabilním ID států a regionů. Ostrovy nebo části oddělené při kreslení mohou patřit k jednomu ID. Při změně příslušnosti převeď celé ADM1. Zjednodušení geometrie při oddálení nesmí ovlivnit výpočty.
- Ukládej vektorové dlaždice v PMTiles a podávej je přes HTTP s podporou požadavků Range. Barvy aktualizuj přes stabilní identifikátory a feature-state. Vnější hranice kresli podle vztahu sousedních ploch, aby po změně státnosti nezůstala na mapě stará čára. I oddálená mapa musí respektovat změny.
- Přes REST načítej počáteční přehled, podrobnosti vybraných zemí a regionů, časové řady a stránkované zprávy. Přes SignalR posílej pouze změny s číslem předchozí a nové revize, obvykle nejvýše pětkrát za sekundu. Při mezeře v revizích obnov konzistentní přehled. Přiblížení ani výběr území nesmí ovlivnit výpočet.
- Ve všech verzích ukládej běhy, příkazy, události a časové řady do SQLite podle oddílu 6.6. Komprimované úplné snímky ukládej pravidelně a na požádání. Snímek obsahuje i čekající události, rozpracované regionální a státní investice, již přijatá rozhodnutí, kalendář, stav rozjednaných reforem a verze pravidel. Přidávej kontrolní součty a ověřuj obnovu po přerušení zápisu.
- Z událostí a měsíčních přehledů sestav historii pro běžné prohlížení. S denními událostmi ukládej i změny stavu potřebné k obnově. Pro obnovu libovolného dne použij předchozí snímek a zapsané denní změny včetně výsledků náhodných voleb. Při obnově historie nic znovu nelosuj. Nová větev má vlastní ID, sdílí minulost po bod oddělení a může se poté vyvíjet odlišně. Po odpojení posledního pozorovatele ve výchozím nastavení simulaci bezpečně pozastav. U hostovaného světa použij politiku běhu podle oddílu 10.1.
- Neposílej celý svět při každém kroku. Uchovávej graf významných obchodních a diplomatických vazeb, plánované události ve frontě a seznamy změněných entit. Statistiku sbírej také pro země mimo záběr.

### 6.13 Společné vykreslování ukazatelů

- Každý dostupný ukazatel popiš jednou v katalogu `MapIndicatorDefinition`. Obsahuje stabilní klíč, český název, téma, jednotku, podporované územní úrovně, odkaz na existující výpočet, období, typ zobrazení, pravidla změny, legendu a případnou volbu referenční země nebo komodity. Přidání běžné vrstvy vyžaduje jen její definici a test. Nepřidávej pro každou metriku samostatnou mapovou komponentu ani další simulační stav.
- Pro vybranou vrstvu načti hodnoty podle stabilních ID území a společnou legendu v jedné revizi. Mapa, graf a detail musí používat stejná data a způsob zaokrouhlení. Po přepnutí ukazatele vyčisti staré barvy i u území bez nové hodnoty. Pozdní odpověď na předchozí volbu zahoď. Při načítání nesmí legenda nové vrstvy popisovat stará data.
- Pro živou mapu posílej pouze změny aktivního ukazatele, případně změnu jeho platnosti. Při přepnutí znovu použij načtené geometrie, aktualizuj styl a hodnoty území podle ID. Historický pohled nepřepisuj živými aktualizacemi. Výpočet světa musí být stejný i s vypnutou mapou.

### 6.14 Fyzická mapa a výkon

1. Z jednoho verzovaného balíčku geografických podkladů připrav při importu dvě sady výstupů. Klient dostane dlaždice reliéfu, krajinného pokryvu, vodstva a názvů. Server dostane kompaktní profily území a údaje existujících vazeb. Žádný pixel, úsek řeky ani vrchol není samostatnou simulační jednotkou.
2. V MapLibre GL JS použij pro stínování zdroj `raster-dem` a vrstvu `hillshade`, pro méně výkonná zařízení umožni předpočítanou stínovanou vrstvu. Řeky, jezera, hranice a popisky vykresli z vektorových dlaždic. Pro základní verzi postačí 2D pohled se stínováním. Přepínej viditelnost a průhlednost vrstev v jedné mapě. Zachovej výběr podle stabilního ID i po načtení dlaždic.
3. Stahuj pouze viditelné dlaždice v odpovídajícím rozlišení a drž omezenou mezipaměť. Statický podklad neposílej přes SignalR. V čase aktualizuj jen změněné překryvy a dotčené vazby. Při výpadku podkladu musí dál fungovat běh světa, politické hranice i výběr regionu. Změř první načtení, opakované přepnutí a plynulost posouvání na mobilu i počítači.
4. Podíly pokryvu počítej plošně s korekcí na zeměpisnou šířku. Odděl reliéf, pokryv, dlouhodobé klima a aktuální počasí. Horský les se tak může zobrazit jako les se stínováním. Při převodu regionu do jiného státu zachovej jeho geografii a změň jen dotčené politické a hospodářské vazby. Verzi geografických dat ulož s během.

### 6.15 Živé vrstvy mapy a vykreslování pohybu

**Statické podklady.** Vstupní balíček obsahuje katalog významných uzlů, jejich mapové značky a zjednodušenou geometrii civilních spojení v několika úrovních detailu. Uzel odkazuje na region nebo přímo na stát bez regionů. Ke každému připoj druh, využití, časovou platnost, dobové názvy, zdroj, míru přesnosti a význam pro zobrazení. Použij stejný princip verzování jako u vlajek. Vojenské značky vyjadřují příslušnost k regionu ve scénáři. Samostatnou souřadnicí města ani letiště nevzniká nová simulační úroveň.

**Dynamická data.** Přidej dotaz na aktivní mapové vrstvy podle větve, revize, data, úrovně, viditelného výřezu a volitelného státu či komodity. Vrať údaje o souhrnných civilních tocích, využití přepravy a vojenské přítomnosti. Statické tvary načítej podle ID z verzovaných podkladů. Přes SignalR přenášej pouze změny a odstraněné záznamy. Při ztrátě návaznosti načti nový přehled příslušné vrstvy. Poloha animované ikony v konkrétním snímku nepatří do SQLite, snímku hry ani síťové zprávy.

- **Obchodní lodě.** Připrav zjednodušené námořní spojnice vedené po vodě. Při importu kontroluj průchod přes pevninu, včetně zjednodušených úrovní mapy. Využij doložená civilní vodní spojení a průplavy. Pokud vhodná geometrie chybí, zobraz tok v detailu a označ koncové přístavy. Nevytvářej pohyb po přímce přes souš.
- **Nákladní letadla.** Pro vizualizaci vytvoř mezi letišti oblouk na glóbu, zohledni přechod přes poledník ±180° a orientuj značku podle tečny v promítnuté mapě. Rozdělení při přechodu mezi dlaždicemi nesmí zdvojit objem toku. Geometrie vyjadřuje ekonomické spojení mezi dvěma místy.
- **Animace.** Pro každý zobrazovaný tvar předpočítej kumulativní vzdálenosti jeho bodů. Prohlížeč plynule posouvá omezený počet značek podle času, směru a potvrzeného stavu vazby. Ikony rozlož podél čáry podle stabilního klíče a při změně objemu je přidávej či odebírej postupně. Počet i rychlost značek mohou být pro čitelnost omezené. Trvání animace nevstupuje do účetnictví.
- **Pauza a rychlost.** Při rychlosti 1 den za minutu ukaž plynulý pohyb srozumitelný i mezi dvěma herními dny. Při pauze zastav animace. Při rychlém běhu přejdi na přehled významných směrů, šipky a omezený počet pohybujících se ikon. Historické období zobraz ve výchozím stavu jako statický snímek. Po návratu naživo vycházej z nové revize. Respektuj systémové omezení pohybu a nabídni vlastní vypínač animací.
- **Výkon.** Vykresluj symboly hromadně v mapové vrstvě. Nepoužívej jednu komponentu Vue nebo HTML prvek pro každé vozidlo. Statické podklady odděl od měnící se vrstvy ikon. Při větším počtu spojení připrav geometrii ve Web Workeru a změř výkon dávkového vykreslení. Udržuj stabilní výběr nejvýznamnějších toků podle filtru a přiblížení, aby mapa při drobném posunu neblikala. Vybraný tok má přednost. Odstranění nepodstatných ikon se nesmí projevit v celkových statistikách ani ve výsledku simulace.

**Historické podklady.** V civilní části začni přehledem velkých přístavů a letišť, které prokazatelně fungovaly k 1. 1. 2000. Význam posuzuj odděleně podle objemu nákladu, počtu cestujících a významu pro spojení země se světem. Umožni zobrazit i hlavní uzel malého státu. Chybějící data označ. Při změně názvu nebo hranice zachovej stabilní ID a starší mapové pohledy. U civilních uzlů s neznámým podílem na regionálním provozu zobrazuj statistiku za celý region s jasným popiskem. Nenásob ji počtem značek. Na současné lety nebo polohy lodí se aplikace za běhu nenapojuje.

### 6.16 Výpočet a historie bitev v M4

- **Doména.** Do stávajícího modulu konfliktů v `WorldSim.Simulation` přidej čistý výpočet `ResolveBattleDay`. Dostane potvrzený stav, datum, vypořádanou účast, společné podmínky a případný los. Vrátí návrh dalšího stavu, rozklad změny a odkazy na navržené důsledky. Databázi, čas počítače, mapu ani SignalR přímo nevolá. Rozhodnutí o správě území následuje až po sjednocení výsledků za region.
- **Denní krok.** Do fáze 2 oddílu 6.4 patří dohodnuté změny a účinnost příměří. Ve fázi 3 vypořádej nároky na účast, vyhodnoť aktivní bitvy a seskup výsledky. Ve fázi 4 vyřeš společné účinky s příslušnými moduly. Dopady vstupující do měsíční uzávěrky započti před jejím uzavřením. Nová rozhodnutí z uzávěrky směřují do dalšího období. Změna z jedné bitvy nesmí zpětně ovlivnit jinou ve stejné fázi dne.
- **SQLite a obnova.** Použij jedinečný klíč `(RunId, BranchId, BattleId, Day)` pro denní výsledek a jedno uzavření na bitvu a větev. Pro aktivní záznamy normalizuj pořadí identifikátorů dvojice a vynucuj jedinečnost v rámci války, regionu a větve. Pro dotazy indexuj válku, region a datum. Ulož spolu s denní revizí i ukončení, čekající rozhodnutí a časově platné dohody. U dlouhého přerušení stačí interval beze změn, ze kterého čtecí vrstva sestaví dny s nulovým pohybem. Snímek obsahuje osm posledních hodnot potřebných pro pat, sled potvrzení obratu, průběžné počty a odkazy na společné účinky. Nepřenášej celý deník v každém snímku.
- **Web.** Do překryvu odešli jen změny viditelných souhrnů a ID milníků. Po obnovení spojení načti chybějící historii podle revize. Při rychlém běhu dovol sloučit průběžné hodnoty do poslední, významné události zachovej všechny. Přehrávání používá uložené výsledky a stejný časový řez pro správu, vlajky i statistiky. Pro řádek vysvětlení použij data serveru v dané revizi. Web nepřepočítává výsledek.
- **Pořadí implementace.** Nejdříve proveď kontrolní scénář z oddílu 5 v CLI s předepsanými vstupy. Dále připoj účast, počasí, dohody a následky, ověř uložení v průběhu příměří a až poté připoj mapu a kroniku. Pro porovnání použij stejný výpočetní kód. Přehrávač je součástí klienta a čte historii vytvořenou serverem z testovacích vstupů. Při výpočtu nesmí použít pole `expected` jako zdroj výsledků.

### 6.17 Kriminalita a veřejný život v architektuře

1. V `WorldSim.Simulation` vytvoř modul `PublicSafety` s oddělenými výpočty výskytu a evidence, bilancí policie a soudů a přechody stavů občanských sporů. Pracuj s neměnným vstupem kroku. Čisté výpočty nesmějí číst databázi, čas počítače ani UI. Dostupné prostředky a počty pracovníků převezmi od jejich vlastníků po vypořádání nároků.
2. Denně zpracuj jen splatné termíny, aktivní epizody, jednorázové účinky a změny podmínek. Uplatni potvrzené dohody dříve než náhodné podněty téhož dne. Výpadky hodin a služeb předej k vypořádání v období, ve kterém nastaly. Za měsíc uzavři výskyt, oznámení, zásoby práce a statistiky. Vliv uzavřené důvěry a později přijatých rozhodnutí patří až do příštího kroku. Náhodné četnosti při stejných podmínkách vyhodnocuj podle simulovaného času.
3. Počty ukládej jako nezáporné celky s kontrolou přetečení, úvazky a dobu v přesných dílčích jednotkách. Hromadné rozdělení nesmí provádět jeden los na každého obyvatele ani vytvářet řádek na každý skutek. Na území a kategorii stačí souhrn za měsíc, 12 měsíčních skupin otevřených věcí a starší zbytek. Pro ukazatel do 12 měsíců uchovej při přechodu do staršího zbytku uzavřený výsledek příslušné skupiny.
4. Do SQLite zapisuj revize souhrnů a přijaté opravy ve stejné transakci jako zbytek dne. U oprav vyžaduj jedinečný klíč podle běhu, větve, zdroje a ID opravy. U dopadů rozliš cílové území, metriku, období a ID příčiny. Ulož i termíny jednání, nevyřízené závazky, metodu evidence a zbývající dočasné účinky. Historický dotaz respektuje referenční i publikační datum.
5. Při změně správy se územní historie nepřepíše. Otevřené případy a závazky rozděl podle předávacího rozhodnutí právě jednou. U státu bez ADM1 použij přímo státní klíč. Do mapy pošli změny vybraného ukazatele a otevřené epizody v záběru. Detail historie načítej až při výběru. Srovnej čas uzávěrky při stejném počtu regionů a desetinásobné populaci.

## 7. Sestavení historického světa

### Rozhodný okamžik a původ dat

Výchozí stav platí k **1. 1. 2000 na začátku dne**. Později vydané rekonstrukce minulosti jsou přípustné, pokud popisují stav k rozhodnému datu. Roční toky jako vývoz a HDP inicializuj primárně z roku 1999. Celoroční výsledek roku 2000 už zahrnuje budoucí události. Vstupní stav zásob, funkcí a hranic přiřazuj podle data platnosti. Uprostřed roku naměřené hodnoty označ datem a případný přepočet zdokumentuj.

1. Vytvoř časově platný registr států, závislých území, zvláštních správ a sporných oblastí. Zvol jednu popsanou konvenci pro základní seznam, doplň výjimky a odstraň statistické agregáty typu „svět“ a „vysokopříjmové země“. Počet dnešních členských států OSN nepoužívej jako kontrolní součet.
2. Každému zdroji přiřaď verzi, odkaz, licenci, datum získání, kontrolní součet a návod k opakovanému importu. U údajů eviduj referenční období, jednotku, metodu a kvalitu. Vytvoř převodník historických kódů zemí a regionů. U regionálních hranic ověř i rozdíly v názvech a převody oblastí.
3. Prostorová data zpracuj mimo běžící simulaci. Ověř neplatné polygony, mezery, překryvy, ostrovy, enklávy, hranici ±180° a sousednost. Odděl skutečné sousedství společnou hranou od pouhého dotyku v bodě. Ostrovy musí mít dopravní vazby.
4. Preferuj dobovou regionální statistiku, potom doložený přepočet na správné hranice a nakonec označený odhad. Podrobnější geografické podklady lze využít offline při importu. Do simulačního jádra předej pouze agregáty za stát nebo ADM1 a jejich vzájemné vazby. Podrobnější kresbu může zobrazovat mapový klient. Pokud podklady chybí, použij dočasně jen stát a přiznej mezeru v pokrytí. Odliš tuto situaci od státu, kde je samostatná státní úroveň záměrná.
5. Součty počtů a objemů regionů srovnej s národní hodnotou. Procenta, poměry a sazby přepočti z vhodného základu. Národní složení vyznání nevydávej za změřené složení každého regionu. Pokud údaj chybí, nezaměňuj jej za nulu.
6. Vytvoř reprodukovatelný balíček scénáře, mapové dlaždice, seznam zdrojů a report pokrytí. V přehledu rozliš historické měření, rekonstrukci, modelový odhad, chybějící hodnotu a vzniklou simulovanou hodnotu. Zdroje s nejasným oprávněním k distribuci drž mimo veřejný balíček a umožni lokální import oprávněným uživatelem.
7. Do běžícího světa nepřenášej budoucí výsledky voleb, data odchodů politiků, propuknutí válek, krize, vstup států do organizací ani jiné skutečné výsledky. Již oznámené termíny a existující závazky lze zadat s doloženým původem. Budoucí pozorování uchovávej odděleně pro vyhodnocení modelu.

### Historické kontrolní případy

| Kontrola při startu | Očekávaný stav |
|---|---|
| Česko | Prezident Václav Havel, předseda vlády Miloš Zeman. Země je členem NATO, dosud mimo EU. Vstup do EU v roce 2004 nesmí být vynucený. |
| České regiony | 14 krajů včetně Prahy. Použij dobové názvy Budějovický, Jihlavský, Brněnský a Ostravský kraj. Moderní názvy mohou sloužit jako vyhledávací aliasy. Ověř také dobové hranice. |
| Civilní přístavy a letiště | K 1. 1. 2000 ověř provoz, dobový název, význam a územní přiřazení vybraných uzlů. Novější zařízení se nesmějí objevit zpětně. Mapové značky pro vojenské využití odliš od přesně lokalizovaných civilních bodů. |
| Měny a měnové unie | K 1. 1. 2000 ověř všechna členství, včetně měnových unií mimo Evropu. Eurozóna má 11 členů se společnou měnovou politikou. Národní hotovost při startu nezakládá další měnovou autoritu. Odliš měnovou unii od EU. Česko má českou korunu a vlastní měnovou politiku. |
| Pokrytí měn | Každý stát má k datu právě jednu primární měnu a jednu účinnou měnovou autoritu, vlastní nebo sdílenou v unii. U historicky cizího platidla mimo unii zobraz označenou herní odchylku. Změny po startu neprováděj pouze na základě znalosti pozdější historie. |
| Mezinárodní organizace | K 1. 1. 2000 má EU 15 členů, NATO 19. Ověř jednotlivé členy, složení orgánů a platná pravidla. Příští rozšíření vyžaduje výsledek jednání v simulaci. |
| Hospodářství | Na začátku roku ověř zásoby, měny, jednotky, ceny, objem výroby, dovozní vazby, splatný dluh a jeho úročení. Rozpočtová hotovost a devizové rezervy se nepřekrývají. |
| Jaderná politika | Načti doložený veřejný stav, smlouvy a výslovné záruky platné 1. 1. 2000 a [výchozí počty hlavic](calibration/warhead-estimates.md). Pozdější závěry přezkumných konferencí ani budoucí změny dohod nepředepisuj. |
| Přelom zemědělského roku | Inicializuj zásoby jídla a zaznamenej probíhající zemědělskou sezonu. Výsledek nové sklizně vstoupí do bilance v době vypořádání. |
| Balkán | Svazová republika Jugoslávie zahrnuje Srbsko a Černou Horu. Kosovo má zvláštní správu UNMIK. Zobrazení musí rozlišit stát a správu. |
| Súdán | Jediný stát, ve kterém lze sledovat odlišné regiony a vnitřní konflikt. Samostatný Jižní Súdán do počátečního seznamu nepatří. |
| Východní Timor | Zachyť přechodnou správu UNTAET a probíhající politický proces. Budoucí výsledek ponech simulaci. |

U složitých historických správ nejprve připrav jedinou nepřekrývající se sadu přímých regionů státu. Zvláštní právní postavení lze evidovat v popisu správy a na politické mapě. Pokud by podrobnější členění vytvořilo třetí úroveň, označ zjednodušení a dále je nerozvíjej. Celé území se do každého součtu započte jen jednou.

## 8. Výzkum a zdroje pro implementaci

Zdroj podrobnější než region používej pouze k přípravě souhrnné statistiky. Ověř pokrytí roku 2000, dobové hranice, definici a možnost dalšího šíření dat. Novější statistiku nepřebírej zpětně bez zdůvodnění. Odkazy slouží jako podklady, hodnoty pravděpodobností a vah v zadání jsou návrhy pro simulaci.

### Instituce, ekonomika a veřejné služby

- [Pathways for Peace](https://www.worldbank.org/en/topic/fragilityconflictviolence/publication/pathways-for-peace-inclusive-approaches-to-preventing-violent-conflict)
- [Geoeconomic Fragmentation and Commodity Markets](https://www.imf.org/en/publications/wp/issues/2023/09/28/geoeconomic-fragmentation-and-commodity-markets-539614) · [Review of Maritime Transport 2024](https://unctad.org/system/files/official-document/rmt2024overview_en.pdf)
- [World Social Report 2023](https://www.un.org/development/desa/pd/sites/www.un.org.development.desa.pd/files/undesa_pd_2023_wsr-fullreport.pdf) · [Groundswell](https://documents1.worldbank.org/curated/en/833851631206460086/pdf/Groundswell-Part-II-Internal-Climate-Migration-in-Eastern-Europe-and-Central-Asia.pdf)
- [The Innovation Paradox](https://openknowledge.worldbank.org/bitstream/handle/10986/28341/9781464811609.pdf)

### Kriminalita, policie a veřejný život

- [Eurostat – rozdíly mezi statistikami kriminality](https://ec.europa.eu/eurostat/web/crime/information-data) · Před porovnáním ověř jednotku, právní definice, zahrnuté kategorie, míru oznamování a přerušení časové řady.
- [UNODC – metodika statistik policie](https://unodc.org/documents/data-and-analysis/statistics/Statistical_guideline_Police_Forces.pdf) · Použij pro definice a převod údajů o kriminalitě a personálu. Pro rok 2000 hledej dobové statistické ročenky a historické řady UN-CTS s odpovídajícím referenčním obdobím.
- [OSN – indikátor 16.3.1](https://unstats.un.org/sdgs/metadata/files/Metadata-16-03-01.pdf) · Průzkum mezi oběťmi sleduje podíl lidí, kteří věc oznámili. Parametr p v tomto modelu je podíl oznámených skutků. Převod vyžaduje zdokumentovanou metodu.
- [ACLED – metodika událostí](https://acleddata.com/sites/default/files/wp-content-archive/uploads/dlm_uploads/2024/10/ACLED-Codebook-2024-7-Oct.-2024.pdf) · Podklad pro rozlišování veřejných akcí. Ověř časové a místní pokrytí. Chybějící záznam o protestu nepovažuj za důkaz, že žádný neproběhl.

Modernější metodiky slouží k definování veličin. Nepřenášej z nich dnešní četnosti do roku 2000. Koeficienty, časové prodlevy i pravděpodobnosti v zadání jsou herní příklady k testování.

### Politické režimy a armáda

- [V-Dem](https://v-dem.net/about/v-dem-project/) · [Chapel Hill Expert Survey](https://www.chesdata.eu/s/1999-2019_CHES_codebook.pdf)
- [World Values Survey](https://www.worldvaluessurvey.org/AJDocumentationSmpl.jsp?CndWAVE=-1&INID=&SAID=-1) · [Economic Freedom of the World](https://www.fraserinstitute.org/sites/default/files/2025-09/economic-freedom-of-the-world-2025-annual-report_0.pdf)
- [Socialism](https://plato.stanford.edu/entries/socialism/) · [Karl Marx](https://plato.stanford.edu/entries/marx/) · [Libertarianism](https://iep.utm.edu/libertar/)
- [SIPRI – vymezení vojenských výdajů](https://www.sipri.org/databases/milex/definitions) · [metodika dat](https://www.sipri.org/databases/milex/sources-and-methods) · [DCAF – The Armed Forces](https://www.dcaf.ch/sites/default/files/publications/documents/DCAF_BG_10_TheArmedForces_EN_Jul2022.pdf)

### Konflikty, mezinárodní organizace, zemědělství a katastrofy

- [UCDP Conflict Termination](https://ucdp.uu.se/downloads/monadterm/UCDPConflictTerminationDataset_v4_2024_Codebook.pdf) · [zásady mírových operací OSN](https://peacekeeping.un.org/en/principles-of-peacekeeping)
- [Chartu OSN, zejména články 18 a 27](https://www.un.org/en/about-us/un-charter/full-text) · [hlasování Rady bezpečnosti](https://main.un.org/securitycouncil/en/content/voting-system) · [konsensus NATO](https://www.nato.int/en/what-we-do/introduction-to-nato/consensus-decision-making-at-nato) · [článek 5](https://nato.int/en/what-we-do/introduction-to-nato/collective-defence-and-article-5) · [NATO v roce 1999](https://archives.nato.int/uploads/r/null/1/3/137978/0340_The_Reader_s_Guide_to_the_NATO_Summit_in_Washington_1999_ENG.pdf) · [historii rozšiřování EU](https://ec.europa.eu/eurostat/statistics-explained/index.php?title=Glossary%3AEU-15)
- [WTO v roce 1999](https://www.wto.org/englIsh/thewto_e/minist_e/min99_e/english/about_e/19dis2_e.htm) · [výroční zpráva MMF za rok 1999](https://www.imf.org/-/media/websites/imf/imported-flagship-issues/external/pubs/ft/ar/1999/pdf/_file7pdf.pdf) · [Světová banka o obnově po pohromách](https://documents1.worldbank.org/curated/en/396321468161661084/pdf/366150Hazards0and0risks01PUBLIC1.pdf) · [formy potravinové pomoci WFP](https://www.wfp.org/wfp-assistance?type=publication)
- [UNDRR](https://www.undrr.org/terminology/disaster-risk) · [ERA5](https://climate.copernicus.eu/climate-reanalysis) · [metodické poznámky EM-DAT](https://doc.emdat.be/docs/additional-resources-and-tutorials/faq/)
- [Kalendář FAO](https://cropcalendar.apps.fao.org/?language=en&pagename=%2Fwelcome.do) · [obilní bilance GIEWS](https://www.fao.org/giews/data-tools/en) · [AQUASTAT](https://www.fao.org/land-water/resources/tools/databases/aquastat/en)

### Demografie a zahraniční vztahy

- [Metodika UN World Population Prospects](https://population.un.org/wpp/assets/Files/WPP2024_Methodology.pdf) · [UN International Migrant Stock](https://www.un.org/development/desa/pd/content/International-migrant-stock) · [Definice věkové závislosti Světové banky](https://databank.worldbank.org/metadataglossary/gender-statistics/series/SP.POP.DPND)
- [COW Diplomatic Exchange](https://correlatesofwar.org/data-sets/diplomatic-exchange/) · [COW Bilateral Trade](https://correlatesofwar.org/data-sets/bilateral-trade/) · [hlasování Valného shromáždění OSN](https://digitallibrary.un.org/record/4060887)

### Vzdělání, doprava, zdravotnictví, vlajky a vývoj

- [UNESCO UIS Data Browser](https://databrowser.uis.unesco.org/) · [poznámky k historickému pokrytí](https://uis.unesco.org/sites/default/files/documents/education-statistics-faq-en.pdf)
- [železniční nákladní dopravu](https://data.worldbank.org/indicator/IS.RRS.GOOD.MT.K6) · [počty letecky přepravených cestujících](https://data.worldbank.org/indicator/IS.AIR.PSGR)
- [WHO Global Health Expenditure Database](https://www.who.int/teams/health-financing-and-economics/health-financing/expenditure-tracking/data-and-analytics) · [zdravotnického personálu WHO](https://www.who.int/publications/i/item/9789240122925)
- [Časová osa státních vlajek](https://commons.wikimedia.org/wiki/Country_flags) · [přehled historických vlajek](https://commons.wikimedia.org/wiki/Historical_flags) · [jeho podmínky dalšího užití](https://commons.wikimedia.org/wiki/Commons%3AReuse) · [Jižní Afrika](https://www.gov.za/about-sa/national-flag-0) · [ústava Nepálu](https://nic.gov.np/files/new_files/constitution-of-nepal.pdf)
- [SDK .NET 11](https://dotnet.microsoft.com/en-us/download/dotnet/11.0) · [cílové frameworky](https://learn.microsoft.com/en-us/dotnet/standard/frameworks/) · [volba SDK](https://learn.microsoft.com/en-us/dotnet/core/tools/global-json) · [nastavení analyzátorů](https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/predefined-configurations) · [dotnet format](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-format)
- [BenchmarkDotNet](https://benchmarkdotnet.org/Configs/Diagnosers.htm) · [dotnet-counters](https://learn.microsoft.com/en-us/dotnet/core/diagnostics/dotnet-counters) · [diagnostika .NET](https://learn.microsoft.com/en-us/dotnet/core/diagnostics/specialized-diagnostics-overview)

### Dlouhodobé změny a technologie

- [ALFRED](https://alfred.stlouisfed.org/help/downloaddata) · [World Development Report 2017](https://ppp.worldbank.org/sites/default/files/2022-05/WDR_2017.pdf)
- [Analýza ECB o hypotékách a spotřebě](https://www.ecb.europa.eu/press/economic-bulletin/articles/2025/html/ecb.ebart202504_01~b621c01098.en.html) · [OECD o nákladech na bydlení podle příjmů](https://www.oecd.org/content/dam/oecd/en/data/datasets/affordable-housing-database/hc1-2-housing-costs-over-income.pdf) · [databáze neformální ekonomiky Světové banky](https://www.worldbank.org/en/brief/2024/01/09/informal-economy-database)
- [C# 15](https://learn.microsoft.com/dotnet/csharp/whats-new/) · [Vue 3.5.47](https://github.com/vuejs/core/releases/tag/v3.5.47) · [Vite 8.4.1](https://github.com/vitejs/vite/releases/tag/v8.4.1) · [Node.js 26 LTS](https://nodejs.org/en/blog/release/v26.13.0/) · [TypeScript 7 a kompatibilita nástrojů](https://devblogs.microsoft.com/typescript/announcing-typescript-7-0/) · [typová kontrola ve Vue](https://vuejs.org/guide/typescript/overview.html)
- [MapLibre GL JS 6](https://maplibre.org/maplibre-gl-js/docs/guides/v5-to-v6-migration-guide/) · [podpora MLT](https://maplibre.org/maplibre-tile-spec/implementation-status/) · [WebGPU](https://developer.mozilla.org/en-US/docs/Web/API/WebGPU_API) · [OpenAPI v ASP.NET Core](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/openapi/aspnetcore-openapi?view=aspnetcore-11.0) · [SignalR a MessagePack](https://learn.microsoft.com/en-us/aspnet/core/signalr/messagepackhubprotocol?view=aspnetcore-11.0)
- [SQLite WAL](https://www.sqlite.org/wal.html) · [OpenTelemetry .NET](https://opentelemetry.io/docs/languages/dotnet/) · [generování kódu System.Text.Json](https://learn.microsoft.com/dotnet/standard/serialization/system-text-json/source-generation-modes)

### Další datové sady a dokumentace

- [CShapes 2.0](https://icr.ethz.ch/data/cshapes/)
- [UN SALB](https://www.un.org/geospatial/en/salb) · [IPUMS podle roku sčítání](https://international.ipums.org/international/gis_yrspecific_1st.shtml) · [geoBoundaries](https://www.geoboundaries.org/api)
- [UN World Population Prospects](https://population.un.org/wpp) · [WorldPop 2000–2020](https://hub.worldpop.org/Global1_2000-2020) · [UNHCR](https://www.unhcr.org/refugee-statistics/download/)
- [V-Dem](https://www.v-dem.net/data/the-v-dem-dataset/) · [Worldwide Governance Indicators](https://www.worldbank.org/en/publication/worldwide-governance-indicators) · [International IDEA](https://www.idea.int/data-tools/data/electoral-system-design-database) · [Archigos](https://www.rochester.edu/college/faculty/hgoemans/data.htm)
- [COW World Religion Data](https://correlatesofwar.org/data-sets/world-religion-data/) · [ETH Ethnic Power Relations](https://icr.ethz.ch/data/epr/core/beta.html)
- [World Development Indicators](https://wdi.worldbank.org/tables) · [WoRLD](https://www.imf.org/en/topics/fiscal-policies/world-revenue-longitudinal-database) · [Public Finances in Modern History](https://www.imf.org/external/datamapper/datasets/FPP)
- [UN Comtrade](https://comtrade.un.org/en/trade-statistics) · [EIA](https://www.eia.gov/international/data/) · [USGS](https://www.usgs.gov/centers/national-minerals-information-center/statistical-summary) · [FAOSTAT](https://www.fao.org/faostat/en/)
- [Výdaje na výzkum a vývoj](https://data.worldbank.org/indicator/GB.XPD.RSDV.GD.ZS) · [historické ukazatele ITU](https://www.itu.int/ITU-D/ict/material/LCW190_en.pdf)
- [UCDP](https://ucdp.uu.se/downloads/) · [National Material Capabilities](https://correlatesofwar.org/data-sets/national-material-capabilities/) · [Formal Alliances](https://correlatesofwar.org/data-sets/formal-alliances/)
- [MapLibre GL JS](https://maplibre.org/maplibre-gl-js/docs/API/classes/Map/) · [PMTiles pro MapLibre](https://docs.protomaps.com/pmtiles/maplibre)
- [ČSÚ o krajích](https://csu.gov.cz/produkty/13-6210-07-2007-uzemni_zmeny_v_jihomoravskem_kraji) · [dobové názvy krajů](https://csu.gov.cz/docs/107508/095dd5e2-20d8-a1b7-7175-05db88626a2f/1379-07ch.pdf) · [Pražský hrad](https://www.hrad.cz/cs/prezident-cr/prezidenti-v-minulosti/vaclav-havel) · [Vláda ČR](https://vlada.gov.cz/scripts/detail.php?pgid=1361) · [NATO](https://www.nato.int/en/news-and-events/articles/news/2000/03/12/first-anniversary-of-membership) · [EU](https://european-union.europa.eu/principles-countries-history/eu-countries/czechia_en) · [OSN o Jugoslávii](https://documents.un.org/access.nsf/get?DS=CRC%2FC%2F44%2F2&Lang=E&Open=) · [UNMIK](https://peacekeeping.un.org/en/factsheet/unmik) · [UNTAET](https://peacekeeping.un.org/sites/default/files/past/etimor/etimor.htm) · [Jižní Súdán](https://www.un.org/en/about-us/member-states/south-sudan)

### Civilní doprava a zobrazení obchodních toků

- [UNECE – příručka UN/LOCODE](https://unece.org/fileadmin/DAM/cefact/locode/UNLOCODE_Manual.pdf) · Pomůcka ke sjednocení názvů míst a dopravních funkcí. Pro existenci, význam a přesnou polohu civilního uzlu v roce 2000 vyžaduj další dobový podklad. Kód obchodního místa nemusí identifikovat jednotlivý terminál.
- [Světová banka – kontejnerová doprava v přístavech](https://data.worldbank.org/indicator/IS.SHP.GOOD.TU) · [Letecká nákladní doprava](https://data.worldbank.org/indicator/IS.AIR.GOOD.MT.K1) · TEU, tuny a tunokilometry eviduj zvlášť. Celostátní ukazatele lze využít ke kontrole řádu velikosti, samy o sobě neurčují konkrétní spojení.
- [MapLibre GL JS – animace symbolu podél linie](https://maplibre.org/maplibre-gl-js/docs/examples/animate-a-point-along-a-route/) · Princip pro civilní obchodní proudy. Při zobrazení mnoha vazeb ověř dávkové vykreslování a limity na mobilním zařízení.

### Fyzická mapa a podklady pro rok 2000

- [USGS – globální výšková data](https://www.usgs.gov/faqs/where-can-i-get-global-elevation-data) · Pro reliéf prověř GMTED2010. Pozdější výškopis používej jako označenou aproximaci stabilního reliéfu. Prověř časově proměnlivé prvky, zejména přehrady, ledovce a pobřeží.
- [Natural Earth – fyzická mapa](https://www.naturalearthdata.com/downloads/10m-physical-vectors/) · Řeky, jezera, pobřeží a orientační geografické názvy pro přehledová měřítka. Rozsah popisku pouště ani tvar zjednodušené čáry nepoužívej k výpočtu dopadu na region.
- [Copernicus – historický krajinný pokryv](https://cds.climate.copernicus.eu/datasets/satellite-land-cover?tab=overview) · Pro začátek roku 2000 upřednostni roční vrstvu 1999. [WorldClim – historické měsíční údaje](https://www.worldclim.org/data/monthlywth.html) mohou dodat například klimatický základ z let 1970–1999. Pouště odvozuj z dlouhodobé suchosti a povrchu. Samotná nezarostlá plocha nestačí. Budoucí skutečné počasí do běhu nepřenášej.
- [MapLibre GL JS – vykreslení stínovaného reliéfu](https://maplibre.org/maplibre-gl-js/docs/examples/add-a-hillshade-layer/) · Při sestavování scénáře ověř licenci a možnost distribuce jednotlivých zdrojů. Ukázkové vzdálené servery nepoužívej jako povinnou součást aplikace.

### Architektura, čas, účty a souběžné zápisy

- [TimeProvider v .NET](https://learn.microsoft.com/en-us/dotnet/standard/datetime/timeprovider-overview) · [Testování přes FakeTimeProvider](https://learn.microsoft.com/en-us/dotnet/core/extensions/timeprovider-testing) · [Služby na pozadí v ASP.NET Core](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/host/hosted-services?view=aspnetcore-11.0)
- [ASP.NET Core Identity](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/identity?view=aspnetcore-11.0) · [Ochrana požadavků proti CSRF](https://learn.microsoft.com/en-us/aspnet/core/security/anti-request-forgery?view=aspnetcore-11.0) · [Uživatelé a skupiny v SignalR](https://learn.microsoft.com/en-us/aspnet/core/signalr/groups?view=aspnetcore-11.0)
- [Transakce v EF Core](https://learn.microsoft.com/en-us/ef/core/saving/transactions) · [Omezení poskytovatele SQLite](https://learn.microsoft.com/en-us/ef/core/providers/sqlite/limitations) · [Transakce v Microsoft.Data.Sqlite](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/transactions)
- [SQLite – souběh, checkpointy a oprava WAL-reset](https://sqlite.org/wal.html) · [Nastavení připojení SQLite](https://sqlite.org/pragma.html) · [Zálohování za provozu](https://www.sqlite.org/backup.html)

### Reakce ekonomiky, růst a turistika

- [Saez, Slemrod a Giertz – pružnost zdanitelného příjmu](https://pubs.aeaweb.org/doi/10.1257/jel.50.1.3) · [Trabandt a Uhlig – rozdíly mezi Lafferovými křivkami](https://www.nber.org/papers/w15343) · [OpenStax – pružnost a přenos daní](https://openstax.org/books/principles-economics-2e/pages/5-key-concepts-and-summary)
- [MMF – komparativní výhoda](https://www.imf.org/en/publications/fandd/issues/series/back-to-basics/trade) · [OpenStax – ekonomické dohánění](https://openstax.org/books/principles-macroeconomics-2e/pages/7-4-economic-convergence) · [Světová banka – zavádění technologií a produktivita](https://www.worldbank.org/en/topic/competitiveness/publication/technology-adoption-by-firms-in-developing-countries)
- [MMF – Okunův zákon v různých ekonomikách](https://www.imf.org/-/media/websites/imf/imported-full-text-pdf/external/pubs/ft/wp/2013/_wp1310.pdf) · [ECB – Phillipsova křivka](https://www.ecb.europa.eu/pub/pdf/scpwps/ecb.wp2400~6e8bfb6fd2.en.pdf) · [St. Louis Fed – Fisherův vztah](https://www.stlouisfed.org/publications/regional-economist/april-2014/the-ups-and-downs-of-inflation-and-the-role-of-fed-credibility)
- [Fed – pravidla pro měnovou politiku](https://www.federalreserve.gov/monetarypolicy/policy-rules-and-how-policymakers-use-them.htm) · [MMF – omezení pevného kurzu](https://www.elibrary.imf.org/view/journals/061/2026/006/article-A001-en.xml) · [ECB – počátky měnové unie](https://www.ecb.europa.eu/ecb/history-arts-culture/history/emu/html/index.en.html) · [ECB – zavedení hotovosti](https://www.ecb.europa.eu/euro/intro/html/index.en.html)
- [OSN – satelitní účet cestovního ruchu](https://unstats.un.org/unsd/tradeserv/tsa%20rmf%202008%20edited%20whitecover.pdf) · [MMF – rozdíl mezi cestovními výdaji a mezinárodní přepravou osob](https://data.imf.org/-/media/iData/External-Storage/Documents/FB1F86C7158646DDB554D0882F1F2A3B/en/3-BPM6-com-guide.pdf)
- Zdroje poskytují metodiku a podklady pro ověření. Číselné parametry kontrolních scénářů jsou herní příklady. Při startu v roce 2000 nevkládej do odhadů budoucí hospodářské výsledky.

### Národní účty, měnová politika a mezinárodní závazky

- [Eurostat – složky HDP a přidaná hodnota](https://ec.europa.eu/eurostat/cache/metadata/en/namq_10_gdp_esms_ie.htm) · [Metodika indexu spotřebitelských cen](https://ec.europa.eu/eurostat/statistics-explained/index.php?title=HICP_methodology) · [ECB – přenos změn měnové politiky](https://www.ecb.europa.eu/mopo/intro/transmission/html/index.en.html)
- [MMF – definice rozpočtových ukazatelů](https://www.elibrary.imf.org/display/book/9798229042512/CH003.xml) · [MMF – struktura běžného účtu a mezinárodní nerovnováhy](https://www.elibrary.imf.org/view/journals/007/2026/006/article-A001-en.xml)
- [OSN – historie a přezkumné konference NPT](https://www.un.org/en/conferences/treaty-on-the-non-proliferation-of-nuclear-weapons-npt-2026/background) · [Mezinárodní výbor Červeného kříže – humanitární následky jaderných zbraní](https://www.icrc.org/en/article/faq-nuclear-weapons)
- Metodické zdroje vysvětlují pojmy a návaznosti. Herní váhy, reakce vlád a koeficienty cen vyžadují vlastní kalibraci. Skutečné události po 1. 1. 2000 neurčují další vývoj běhu.

### Podklady k volitelným zpřesněním v oddílu 4.8

- [Eurostat o regionální ekonomice a dojížďce mezi Prahou a Středními Čechami](https://ec.europa.eu/eurostat/statistics-explained/index.php?title=Economy_at_regional_level) · Rozlišení místa tvorby HDP a příjmu obyvatel.
- [Relative Economic Performance and the Incumbent Vote](https://doi.org/10.1086/693908) · Vliv domácího i zahraničního srovnání na hodnocení vlády se mezi zeměmi liší.
- [Coalition Agreements and Cabinet Governance](https://academic.oup.com/book/51764/chapter-abstract/420473759) · Úloha koaličních dohod a společných politických priorit.
- [Světová banka o nákladech odkládání údržby](https://ppp.worldbank.org/sites/default/files/2022-03/Final-LOW_WB_G20_Report_v4_1JUN_2021.pdf) · Spolehlivost a dlouhodobá použitelnost infrastruktury.
- [OECD o vyrovnávání rozdílů mezi regiony](https://www.oecd.org/content/dam/oecd/en/publications/reports/2023/11/fiscal-equalisation-and-regional-development-policies_960b4564/0d28a879-en.pdf) · Příjmové možnosti regionů, potřeby a převody veřejných prostředků.
- [MMF o době splatnosti veřejného dluhu](https://www.elibrary.imf.org/view/journals/001/2026/219/article-A001-en.xml) · Rychlost promítnutí sazeb do výdajů státu.
- [MMF o přesměrování vývozu na další trhy](https://www.elibrary.imf.org/display/book/9798229055079/CH001.xml) · Změny obchodních vazeb po zvýšení cel. Pozdější příklady slouží pouze k návrhu pravidel.

## 9. Testy a podmínky dokončení

### Povinné automatické kontroly

| Oblast | Co má ověření prokázat |
|---|---|
| Rozsah | Český stát má přesně 14 přímých regionů včetně Prahy. Žádný region nemá podřízený region. Import i API odmítnou cíl s podrobnější úrovní. Přiblížení mapy nemění počet simulovaných objektů. |
| Stát bez ADM1 | Samostatně funguje hospodářství, demografie, historie, hlasování i výběr na mapě. Nevznikne umělý kraj a stejná událost se nelosuje dvakrát. |
| Náklady simulace | V izolovaném kroku s pevnými vazbami, událostmi a stejným počtem území vynásob počty obyvatel deseti. Počet záznamů, průchodů a alokací nesmí růst úměrně populaci. |
| Čas a historie | Přestupný rok, pauza, všechny rychlosti, souběžné termíny, přerušení spojení a obnova se zpožděným účinkem. Stejné testovací vstupy a předané losy zachovají účetní výsledky při různých rychlostech. |
| Politika | Součty hlasů a mandátů, koalice, dědění, změna pravomocí, rozdíl programu a praxe, dvě různé cesty k bezstátnímu uspořádání a případná obnova státu. |
| Kriminalita a spravedlnost | Ověř oddělené počty skutků, oznámení a evidence, uzávěrku při nulové kapacitě, převod otevřených věcí, odlišné stáří, dodatečnou opravu i neznámou hodnotu. Při N = 100, O = 60, E = 54 a J = 8 očekávej 62 evidovaných a 38 mimo evidenci. |
| Veřejný život | Ověř dva souběžné regiony se společným tématem, pokojnou akci bez následků, částečné splnění dohody, návrat po termínu, stávku s překryvem, místní epizodu bez protestu a obnovu před termínem kontroly. |
| Vstupní balíček | Spusť v čistém prostředí testy jen se třemi přílohami JSON a zadáním. Zkontroluj všech 11 scénářů, 60 typů událostí, šest kreditních zásahů a platnost vazeb mezi katalogy. Původní webové ukázky se nikde nenačítají. |
| Účetnictví | Všechny příklady oddílu 5, nezáporné fyzické zásoby, správné jmenovatele, nulový základ, převod celého regionu a konzistentní územní součty před změnou i po ní. |
| Daňová politika | Porovnej statický odhad a skutečný průběh po 1, 12 a 36 měsících. Vyžaduj scénář růstu i poklesu inkasa a umožni průběh bez prokazatelného vnitřního maxima. Ověř nezměněný živý běh po dokončení analýzy. |
| Ekonomické vztahy | Otestuj citlivost cen, přenos daní, mezní výnosy, komparativní výhodu a měnovou reakci. Okunův a Phillipsův vztah vyhodnocuj nad řadami mnoha období. Nikdy je nevynucuj druhým ručním zápisem do nezaměstnanosti či cen. |
| Měnová oblast | Jeden záznam každého zasedání bez ohledu na počet členů. Kontroluj kurzové převody, vznik a opuštění unie, rozlišení pevných kurzů a soulad snímků před i po změně. |
| Technologie a turistika | Ověř růst bez náhodného průlomu, regiony s rozdílnou rychlostí zavádění, sezonní kapacitu, blokaci opakovaného prodeje lůžkonocí a správné zaúčtování útrat, bez změny trvalé populace. |
| Makroekonomika | Srovnej obě metody HDP, daňové základy, nezáporné zásoby, mezispotřebu, nominální a reálné veličiny, bilanci bank, úroky, splátky jistiny a vnější financování. Ověř výsledky oddílu 5 a chování v nepeněžním režimu. |
| Jaderná politika | Odlišuj smluvní status, záruky a veřejná očekávání. Zkontroluj krizi, deeskalaci, změnu vlády, nástupnictví, historickou mapu a souhrnné humanitární dopady bez dvojího účtování. |
| SQLite ve všech verzích | Použij skutečný soubor v režimu WAL. Ověř souběh čtení a zápisu, přerušení transakce, opakovaný klíč, plný disk, migraci a obnovu zálohy. Zátěžová zkouška spojí měsíční uzávěrku, požadavky na mapu a od M8 také čerpání kreditů. Změř čekání na zápis i velikost WAL. |
| Regionální bitvy | Ověř změnu vedení, pat, přerušení, obnovu, konec dohodou před výpočtem, vítězství bez změny hranice, odchod člena koalice, vnitrostátní konflikt, dva souběžné nároky i stát bez ADM1. Zkontroluj přesné součty dopadů a čitelnost při nejvyšší rychlosti. |
| Války a diplomacie | Rozlišení nároku a správy, dílčí příměří, civilní kontrola, uchování smluv při výměně vlády, hlasování, rozdíl mezi slibem pomoci a dodávkou. |
| Události | Všech 60 unikátních ID, povolené rozsahy a období, pravděpodobnost 0–1, podmínky, odstupy a prodlevy. Ověř skutečný první účinek a proklik od ukazatele k příčině. Společný šok se nelosuje znovu pro každého příjemce. |
| Tematické mapy | Ověř příklad dvou regionů z oddílu 5, stálost barev v čase, rozlišení chybějící hodnoty a nuly, soulad legendy s detailem, kombinaci s terénem a rychlé přepínání ukazatelů při opožděné odpovědi. Uložení a obnova musí zachovat vysvětlitelnost historické změny režimu. |
| Pohyb a infrastruktura | Ověř příklady oddílu 5 pro smíšenou přepravu, oddělení tranzitu a dovozu, překryvy civilních i vojenských značek a součty sil. Při stejné simulaci porovnej vypnuté a plně zapnuté vrstvy, rychlost mapy i množství přenesených dat. |
| Fyzická mapa a terén | Ve světovém přehledu rozliš Saharu, Nil a Himálaj, po přiblížení Česka Labe a Krkonoše. Ve všech třech režimech stejný bod vybere stejný region. Ověř příklad z oddílu 5, obnovení hry během povodně a shodný stav s vypnutým vykreslováním. |
| Mapa a vlajky | Historická správnost kontrolních případů, pokrytí všech států a dalších subjektů s vlajkou, změna v jedné větvi, dotykové ovládání a čitelnost i bez barevného rozlišení. |

### Priorita kalibrace ekonomiky

V M1 musí projít testy cen, daní, samostatné měny i měnové unie, základního růstu znalostí a kapacity cestovního ruchu. V M5 před uvolněním proveď srovnávací běhy na 1, 3 a 10 let. Z každé dvojice uchovej výchozí podmínky, rozdíl opatření, kontrolní řadu, vývoj inkasa, zaměstnanosti, cen, dluhu a kupní síly. Pro každou citlivou veličinu porovnej alespoň nízkou, střední a vysokou reakci. U výsledků, jejichž znaménko se s parametrem obrátí, zobraz nejistotu. Při kalibraci nesmí být cílem předem vybraná odpověď na politickou otázku.

### Čas, řízení běhu a přenos změn od M0

Testuj pomocí řízeného zdroje času, například `FakeTimeProvider`, bez čekání na skutečné minuty. Samostatně ověř krátkou ukázku v prohlížeči s běžnými hodinami. Pro výchozí scénář počítej od 1. 1. 2000 na začátku dne.

| Kontrola | Očekávaný výsledek |
|---|---|
| Nejpomalejší rychlost | Po 59,999 s je stále 1. 1. Po 60 s nastane 2. 1., po 120 s 3. 1. a po 3 600 s 1. 3. 2000. Celý přestupný rok trvá 366 minut, tedy 6 hodin a 6 minut aktivního běhu. |
| Pauza, uložení a obnova | Po 45 sekundách běh pozastav a ulož. Po hodině pauzy nebo obnovení chybí stále 15 aktivních sekund. Ruční krok v pauze posune jen jeden den a zachová zbývajících 15 sekund. |
| Změna tempa | Po 30 s nejpomalejší rychlosti přepni na 1 den / s. První krok nastane za dalších 0,5 s. Opakované přepínání nesmí vytvářet ani ztrácet zlomky. |
| Nepravidelná obsluha | Při probuzení po 125 aktivních sekundách nejpomalejší rychlosti proveď dva kroky a uchovej 5 sekund postupu. Při 90 dnech za sekundu se provede každý splatný den a každá uzávěrka. |
| Více klientů | Dvě připojení sledují stejnou revizi. Výpadek a následné připojení druhé záložky nemění rychlost ani počet událostí. Opožděná zpráva nepřepíše novější stav. |
| Neúspěšný zápis | Při chybě před potvrzením nevznikne viditelná nová revize. Po potvrzení a chybě přenosu se obnoví již dokončený stav bez druhého provedení příkazu. |

### Kalibrace a výkon

1. Na malém světě průběžně testuj krajní stavy. U náhodných dějů eviduj počet způsobilých případů, očekávaných a skutečných výskytů podle typu a období, četnost na jednotku a sílu dopadů. U demografie porovnej také věkové rozložení, vývoj počtu narozených a migrační saldo. U diplomacie sleduj plnění dohod a nerovnoměrnost obchodní závislosti. Na globálním scénáři sleduj po více bězích rozdělení růstu, inflace, nezaměstnanosti, délky vlád, volební účasti, migrace, četnosti a trvání konfliktů, návratu k násilí po dohodě, škod po katastrofách, délky obnovy, výnosů plodin a počtu měsíců s nedostatkem potravin. Při kalibraci začni 20 nezávislými běhy po 30 letech a u vzácných jevů rozšiř vzorek podle nejistoty odhadu. Přidej jeden stoletý zátěžový běh.
2. Porovnej souhrnné vlastnosti s oddělenými historickými řadami. Zkoumej výsledky i podle regionů a příjmových skupin zemí. Neočekávej, že konkrétní země ve stejném roce zvolí skutečného prezidenta. Před dalším laděním zapiš důvod odchylky a ověř jej na další nezávislé sadě běhů. Uváděj medián, rozpětí a počty pozorování. Dosažitelnost vzácného režimu ověř cíleným scénářem, jeho přirozenou četnost měř samostatně.
3. Měň jednotlivé důležité váhy o ±20 % a kontroluj, zda se svět bez zjevné příčiny nezhroutí, nezamrzne či neskončí vždy stejně. Sleduj oscilace cen, trvalý nedostatek vstupů, nekonečné zadlužování, neustálé převraty i stát, který bez nákladů pohltí všechny sousedy.
4. Jako první výkonnostní cíl použij přibližně 200 politických subjektů a 4 000 regionů. Na zdokumentovaném počítači změř dosažené dny za sekundu, dobu měsíční uzávěrky, paměť a velikost uložené hry. Cílem je 30 simulovaných dní za sekundu při běžném sledování, alespoň 30 snímků za sekundu při posouvání mapy a otevření již načteného detailu do 200 ms v 95 % případů. Nejvyšší rychlost je volitelný výkonový cíl. Čísla jsou zadání pro měření, nikoli naměřené výsledky.

### Výkonnostní zkoušky a hodnocení změn

1. **Od M0** eviduj měření ve verzi Release mimo debugger. Zapiš commit, SDK, OS, CPU, RAM, počet vláken, prohlížeč, rozlišení, velikost scénáře, počet klientů a stav mezipaměti. Změř studený start samostatně. Po zahřátí porovnej alespoň pět vzorků na stejném stroji a uveď rozptyl.
2. **Tři velikosti** · Udržuj malý svět pro rychlé testy, referenční svět přibližně 200 subjektů a 4 000 regionů a zátěžový svět s dvojnásobným počtem regionů a množstvím aktivních vztahů. U každého odliš běh z konzole, běh s mapou a běh s více klienty. V profilovacím scénáři použij stejný soupis vstupních událostí, aby rozdíl nezpůsobil náhodně klidnější rok.
3. **Tři situace** · Změř běžný měsíc, souběh roční a školní uzávěrky a rozsáhlou regionální událost při přepočtu dopravy. Samostatně otestuj načtení historické mapy s vlajkami a snímání stavu během zrychleného času. Pro časové percentily shromáždi dostatek opakování daného typu operace, jinak uveď jednotlivá měření.
4. **Metriky** · Uváděj simulované dny za sekundu, medián a 95. percentil trvání kroků a požadavků, alokace, dobu v GC, velikost spravované haldy, paměť procesu, přenesená data a snímky za sekundu. Pro cenu jednotlivých funkcí použij BenchmarkDotNet s MemoryDiagnoser, pro celý proces dotnet-counters a při hledání příčin dotnet-trace. Do měřeného času nezahrnuj umělé čekání omezovače rychlosti. V celém testu sleduj také prodlevu od uzavření revize simulace po její vykreslení v prohlížeči.
5. **Vyhodnocení** · Cíle z předchozího oddílu ověř na referenčním světě včetně všech modulů. Jako první varovnou hranici zvol opakovaný pokles propustnosti nebo nárůst 95. percentilu odezvy či alokací o více než 10 % proti uloženému základu. Nejprve přeměř mimo kolísající sdílené prostředí. Potvrzenou regresi oprav nebo zdokumentuj příčinu, přínos změny a zbývající náklady. Každou změnu referenčních hodnot vysvětli.
6. **Dlouhý běh** · Ověř několik desetiletí simulace s průběžným ukládáním. U stejného počtu aktivních regionů a událostí kontroluj, že ukončené události, staré projekce a odpojení klienti nezůstávají neomezeně v paměti. Odliš očekávaný růst historie na disku od úniku paměti. Zaznamenej výsledek před i po optimalizaci.

### Co předat po dokončení

- Spustitelnou aplikaci, návod k lokálnímu spuštění, ukázkový běh a scénář světa k 1. 1. 2000 s uvedeným pokrytím.
- Katalog tematických map, legendy, srovnání v čase a ukázku přidání dalšího ukazatele.
- Živé vrstvy námořní a letecké přepravy, významné civilní a vojenské uzly, přehled armád na mapě a kontrolní scénář pro rozdíl mezi obchodem a tranzitem.
- Přepínatelnou fyzickou i kombinovanou mapu, sestavení dlaždic, geografické profily území, vysvětlení vlivu terénu a report pokrytí a licencí.
- Kompletní místní balíček vlajek s verzemi pro historické zobrazení, licenční evidencí, vizuálním přehledem a reportem pokrytí.
- Nástroj pro opakovatelný import, soupis zdrojů a licencí, přehled odhadů, nepokrytých regionů a zjednodušených volebních systémů.
- Katalog událostí s podmínkami, pravděpodobnostmi, prodlevami, navazujícími ukazateli a návodem k přidání nové události.
- Hráčský přehled sazeb, inkasa a měnových oblastí k datu pohledu, interní srovnání daňových scénářů, zprávu o kalibraci a ukázku společného vývoje technologie, cestovního ruchu a směnného kurzu v uzavřených obdobích.
- Popis modelu, jednotek, konfiguračních vah a rozhodování států. Uveď, jak přidat surovinu, změnit volební pravidlo a vytvořit alternativní scénář bez zásahu do enginu.
- Přehled skutečně použitých verzí včetně postupu aktualizace. U technologických experimentů zapiš, co bylo nasazeno, co zůstalo volitelné a co měření nepotvrdilo.
- Výsledky kontrol čistoty kódu, testů a měření výkonu s porovnáním před a po změnách, ukázku obnovení uloženého světa a srovnání skupin běhů s jedinou změnou ve výchozích podmínkách. Rozdíl jedné dvojice průběhů nepřisuzuj automaticky dané změně.
- Stručný přehled hotových, částečných a zbývajících částí. Neoznačuj globální scénář za kompletní, pokud mají celé oblasti pouze zkušební data.

**Předání architektury** · Přilož provozní postup pro SQLite včetně nastavení WAL, testů souběhu a obnovy po chybě disku, schéma závislostí, popis životního cyklu příkazu, verze databázového schématu, postup zálohy a obnovy a měření rychlostí. V M0–M6 ověř funkčnost bez účtů. Společné sledování, přihlášení a zásahy připrav v navazujících etapách. Případné převzetí vlády či editor scénáře je samostatné budoucí rozšíření.

## 10. Účty, denní kredity a zásahy do světa

**Aktuální pravidla M8** · [Změny statistik za kredity](INTERVENTIONS.md) nahrazují starší návrh zásahů níže. Přihlášený hráč může v běžícím World 2000 ihned utratit i malou částku. Zůstatek je součet denních přídělů po odečtení potvrzených plateb. Účinky se sčítají bez společného financování, denních limitů a čekacích dob. Zápis světa a platby probíhá v jediné transakci. Ovládání času zůstává vyhrazeno správci.

<details>
<summary>Původní návrh M7 a M8 před zavedením okamžitých změn statistik</summary>

**Rozsah** · M7 poskytuje přihlášení, denní připisování kreditů, správu herního času a přehled účtů pro administrátora. M8 teprve přidá pravidla pro utrácení a zásahy ve světě.

**Příděl** · Účet získá 100 kreditů za první přihlášení nebo návštěvu v platné relaci za den. Dny se počítají v pásmu Europe/Prague a získané kredity se sčítají. Referenční katalog `svet-2000-zasahy.json` je návrh pro etapu M8.

### 10.1 Druhy světa a oprávnění

| Režim | Kdo řídí kalendář | Kdo může zasahovat |
|---|---|---|
| Lokální a hostované pozorování | Nakonfigurovaný administrátor. Ostatní návštěvníci mohou sledovat stejný svět. | Stávající ruční příkazy jsou dostupné administrátorovi. |
| Interaktivní svět od M8 | Vlastník či správce. Všichni pozorují stejný čas. | Přihlášený účet s oprávněním v daném světě podle povoleného katalogu. Divák může zůstat jen pozorovatelem. |

Vytvářej světy s vypnutými zásahy, dokud tvůrce výslovně nezvolí interaktivní režim. Na mapě i v seznamu světů zobraz režim a verzi pravidel. Prohlížení staršího data je místní volba uživatele. Příkaz smí mířit jen na aktuální živou větev. Při pozastavení světa nové zásahy nepřijímej. Již přijatý příkaz počká do obnovení běhu nebo do vypršení rezervace, podle toho, co nastane dříve.

### 10.2 Přihlášení a rozhraní hráče

- Google, Facebook, Microsoft a GitHub vydávají ověřenou identitu, kterou server přiřadí internímu účtu. Web a API používají stejný HTTPS původ a chráněnou cookie relace. Správcovské příkazy i odhlášení vyžadují ochranu proti CSRF. Klíče relací přetrvají restart. [Nastavení poskytovatelů a správce](ACCOUNTS.md)
- Server ověřuje správce pro spuštění, pauzu, posun času, změnu rychlosti i ruční příkazy. Hub SignalR poskytuje oznámení o aktualizacích.
- Lišta ukazuje kreditní zůstatek přihlášeného hráče. Správce má přístup k přehledu všech účtů a jejich zůstatků.
- V detailu státu otevři **Ovlivnit stát**. Ukaž dostupné i dočasně blokované zásahy, cenu, předpokládaný účinek, trvání, čas nejbližšího dalšího použití a důvod blokace. Při otevření z kraje ukaž zřetelně jméno cílového státu. V potvrzení zobraz předpokládaný zůstatek. Při změně ceny nebo podstatných podmínek vyžádej nové potvrzení.
- Po potvrzení zobraz stav „Čeká na provedení“, po vyřízení konkrétní výsledek. Uživatel může stránku zavřít a později výsledek dohledat. Veřejná zpráva rozliší zásah hráče od přirozeného jevu. Jméno účtu, e-mail, zůstatek a soukromou historii veřejně nezobrazuj.

### 10.3 Denní příděl a oddělení obou kalendářů

Každý účet má jeden společný zůstatek napříč světy, větvemi, zařízeními a otevřenými okny. Kredity jsou nezáporná celá čísla. Při prvním přístupu skutečného dne vznikne denní záznam s jedinečným klíčem `(AccountId, CreditDate)`. Získání zůstatku bezpečně založí chybějící den.

- **Datum přídělu.** Skutečný čas serveru převeď do společného pásma Europe/Prague. Okamžik další obnovy vypočti jako začátek následujícího místního kalendářního dne převedený do UTC. Den při změně letního času může mít 23 nebo 25 hodin. Změna pásma zařízení nesmí založit další příděl.
- **Zůstatek.** Zůstatek je součet získaných denních přídělů. Při prvním přihlášení získá účet 100 kreditů. Po neaktivitě vzniká nárok při nové návštěvě pro aktuální den.
- **Půlnoc.** První návštěva v novém místním dni připíše dalších 100. Aktivní prohlížeč po místní půlnoci načte nový zůstatek.
- **Nezávislost na světě.** Pauza, 90 herních dní za sekundu, opakované přihlášení, export, návrat do historie, nová větev ani smazání běhu neobnoví denní příděl. Do herního snímku se ukládají následky již uskutečněných zásahů. Účty, příděly a nevyřízené požadavky se do kopie světa nepřenášejí.

### 10.4 Katalog a pravidla dopadu

| Zásah | Cena | První účinek | Omezení v herním čase |
|---|---:|---|---|
| Mimořádná rozpočtová pomoc | 20 | Jednorázový vnější příjem 0,5 % běžných příjmů posledního uzavřeného roku | Společný odstup obou rozpočtových zásahů 30 dní |
| Mimořádný rozpočtový výdaj | 20 | Jednorázový vnější výdaj ve stejné výši | Stejná skupina a stejný odstup jako pomoc |
| Dočasné zvýšení připravenosti armády | 30 | Dočasně přidej 2 body k souhrnnému indexu připravenosti státu na stupnici 0–100 | 90 dní, bez souběžného sčítání bonusů |
| Přivolat povodeň | 60 | Vyvolej existující typ `river_flood` ve způsobilé části zvoleného státu | Jedna společná skupina katastrof s odstupem 180 dní |
| Přivolat sucho | 60 | Vyvolej `basin_drought` s návazností na vodu, úrodu a ceny | Stejná skupina katastrof |
| Přivolat zemětřesení | 60 | Vyvolej `major_quake` v regionu s odpovídajícím rizikem | Stejná skupina katastrof |

**Rozpočet.** Základ je poslední uzavřený rok bez mimořádných zásahů. Při startu použij srovnatelný údaj za rok 1999, pokud je dostupný. Vypočti částku v účetních jednotkách cíle ze sazby v bazických bodech. Zaokrouhli jednou podle pravidel měny. Zapiš samostatnou položku vnějšího příjmu nebo výdaje se stejnou protistranou mimo simulované státy. Změnu rezerv, dluhu či nutnost úspor vypořádá běžný rozpočtový modul. Samotný převod nemění přímo HDP, spokojenost ani daně. Pokud chybí fungující rozpočet, kladný základ či nenulový proveditelný dopad, zásah nenabízej.

**Připravenost.** Počítej `min(100, základní hodnota + aktivní bonus)`. Základ se může dál přirozeně měnit. Při hodnotě 99 ukaž v náhledu skutečný okamžitý přínos jednoho bodu. Při 100 nebo bez příslušné instituce zásah odmítni bez útraty. Účinek začínající dnem D platí pro dny D až D + 89. Na začátku D + 90 odeber pouze tento bonus. Jde výhradně o abstraktní herní index na úrovni státu.

**Živelní událost.** Hráč zvolí stát a typ jevu. Server vybere způsobilý region podle podmínek scénáře. U státu bez regionů postupuj podle oddílu 4.7. Geografická způsobilost, již probíhající jev a odstup přirozeného typu dál platí. Pokud není platný cíl, uvolni rezervaci. U schváleného vyvolání vynech náhodný los vzniku. Závažnost a následky určí běžný modul pohrom. Použij jedno ID příčiny i pro přeshraniční následky. Pokud stejná pohroma vznikla mezitím přirozeně, příkaz odmítni. Po vynuceném vzniku nesmí následovat duplicitní přirozený výskyt. Oba původy ve statistikách četností eviduj odděleně.

**Limity.** Pro jednu větev a cílový stát navrhuji denně nejvýše dva zásahy jednoho účtu a pět zásahů celkem od všech hráčů. Z toho může být nejvýše jedna vyvolaná pohroma. Počítej je podle skutečného dne rezervace. Rozpracované rezervace dočasně zabírají místa. Na účet dovol nejvýše jednu čekající operaci napříč světy. Odstup jednotlivých skupin zásahů platí pro celý cílový stát ve větvi bez ohledu na autora a měří se od úspěšného provedení v herních dnech. Zablokuj souběžnou rezervaci stejné skupiny pro tentýž cíl. Nová větev zdědí zbývající herní omezení a aktivní účinky svého výchozího stavu. Původní nevyřízené rezervace zůstanou u původní větve.

**Validace konfigurace.** Při načtení souboru zkontroluj verzi schématu, unikátnost klíčů, existenci odkazovaných událostí, kladné ceny, limity, podporované druhy účinků a názvy ukazatelů. Herní čas u trvání a odstupů označuje přípona `SimulationDays`, skutečný čas u rezervací `RealSeconds`. U všech akcí téže skupiny vyžaduj shodný odstup. Ulož použitou verzi pravidel ke každé operaci. Katalog nesmí provádět kód ani dovolovat zápis do libovolné vlastnosti modelu. Při neplatné konfiguraci zásahy vypni s přesným důvodem a zachovej funkčnost pozorování.

### 10.5 Uložení a atomické vyúčtování

| Záznam | Klíčové údaje a pravidlo |
|---|---|
| `Account`, `WorldMember` | Identita, stav účtu a oprávnění k danému světu. Role správce a možnost utrácet kredity jsou samostatné. |
| `CreditDay` | Unikátní účet a skutečné datum, přiděleno, rezervováno, utraceno, verze pravidel. Databázové kontroly nepřipustí záporné hodnoty ani přečerpání. |
| `CreditEntry` | Neměnný účetní pohyb s datem přídělu, okamžikem v UTC, typem, částkou a odkazem na příkaz. Jediný příděl za den, pro rezervaci právě jedno konečné vypořádání. |
| `Intervention` | ID, účet, klíč opakování, otisk požadavku, větev, cíl, typ, verze katalogu, fixovaná cena a parametry, pořadí, stav a čas vypršení. Unikátní dvojice účtu a klíče opakování platí i přes půlnoc. |
| `TargetUsage`, `ActiveEffect` | Počty a rezervované limity na stát a den, platnost účinku a nejbližší povolené herní datum podle skupiny. Aktivní herní efekt nese ID původního příkazu. |
| `CommandResult`, `WorldEvent`, `Outbox` | Příkaz má jediný konečný výsledek a při úspěchu jednu kořenovou událost. Následných dopadů může být více. Soukromé oznámení o útratě odděl od veřejné zprávy. |

**Životní cyklus** · Náhled nic neblokuje. Po přijetí je požadavek ve stavu `Reserved`. Může skončit právě jedním stavem `Applied`, `Rejected` nebo `Expired`. Předběžně odmítnutý požadavek nemá rezervaci. Ukončený příkaz již nelze znovu otevřít. Klient při ztrátě odpovědi opakuje původní požadavek se stejným klíčem.

1. **Přijetí v první krátké transakci.** Po ověření identity vyhledej klíč opakování ještě před kontrolou dnešních limitů. Stejný požadavek vrátí již známý stav, jiný obsah pod stejným klíčem skončí konfliktem. Ověř členství, režim, cíl, verzi katalogu a náhled. Atomicky rezervuj příslušnou část denního přídělu i limitů a ulož příkaz do trvalé fronty. Při selhání neulož nic z rezervace. Odpověď `202` odešli až po potvrzení.
2. **Výpočet bez dlouhého zámku.** Vlastník větve zařadí příkaz do prvního dosud neuzavřeného dne. Na aktuálním stavu znovu zkontroluje cíl, zákazy, způsobilost a pravidla bonusů. Vypočte návrh dopadu a všechny související změny. Zatím nic nezveřejní.
3. **Provedení ve druhé krátké transakci.** Znovu ověř stav `Reserved`, čas platnosti, oprávnění, revizi světa a limity. V jediném potvrzení zapiš účinek do světa, kořenovou událost, novou revizi a výsledek, převeď částku z rezervované na utracenou, potvrď limity a vlož oznámení. Pokud některá podmínka mezitím přestala platit, návrh s tímto účinkem nesmí být publikován. Zahoď jej a přepočti dotčený krok bez neplatného zásahu.
4. **Odmítnutí nebo vypršení.** Atomicky ukonči stále čekající příkaz, odeber blokaci částky a místa v limitech původního dne, zaznamenej důvod a vyrozuměj uživatele. Navržená platnost rezervace je pět skutečných minut. Uvolňování musí fungovat i při pauze, archivaci světa a po restartu. Závod mezi vypršením a provedením smí vyhrát jen jedna transakce.
5. **Kontrola.** Použij koordinovaný zápis do SQLite, podmíněné změny a unikátní klíče podle oddílu 6.6.1. Při společném vyúčtování více příkazů zachovej pořadí přijetí. Při přechodné chybě opakuj celou příslušnou transakci se stejnými identifikátory. Při ztracené odpovědi nejprve načti uložený výsledek. Pravidelně porovnej součty denního přídělu s deníkem. Nesoulad zablokuje další čerpání dotčeného účtu do vyjasnění.

### 10.6 Rozhraní pro účty a zásahy

| HTTP požadavek pod `/api/v1` | Význam |
|---|---|
| `GET /session` | Přihlášený účet, zůstatek, povolení správce, dostupní poskytovatelé a časová pravidla denního přídělu. |
| `GET /session/sign-in/{provider}`, `POST /session/sign-out` | Přesměrování k poskytovateli nebo ukončení vlastní relace. |
| `GET /admin/accounts` | Stránkovaný seznam účtů a jejich zůstatků pro správce. |
| `GET /me/credit-entries` | Stránkovaná historie vlastních operací. |
| `GET {B}/countries/{countryId}/interventions` | Aktuální nabídka s verzí, názvem, cenou, účinkem, omezeními a důvody nedostupnosti. |
| `POST {B}/interventions/preview` | Nezávazný náhled pro zemi a typ zásahu. Vrací krátkodobé ID nabídky svázané s účtem, větví, cílem, cenou a verzí pravidel. |
| `POST {B}/interventions` | Potvrzení nabídky s hlavičkou `Idempotency-Key`. Server podle návrhu znovu ověří cenu a podmínky. Odpověď obsahuje ID příkazu, stav a disponibilní zůstatek. |
| `GET /me/interventions/{id}` | Stav vlastního požadavku po obnovení stránky, výsledek, případný důvod odmítnutí a odkazy na potvrzené změny. |

Prohlížeč neposílá výši vlastního přídělu, cenu, částku rozpočtové změny, cílový stav ukazatele ani identitu plátce. Hodnoty určuje server z povoleného katalogu. Chyby vracej ve formátu `ProblemDetails` se stabilním strojovým kódem. Rozliš chybějící přihlášení, nepovolený svět, změněnou nabídku, nedostatek kreditů, kolizi příkazů, překročení limitu a dočasnou nedostupnost. Po síťovém výpadku nevytvářej automaticky nový klíč operace.

### 10.7 Podmínky předání M7 a M8

| Případ | Očekávaný výsledek |
|---|---|
| Oprávnění | Anonymní uživatel může sledovat veřejný svět. Přímé volání API, obyčejný řídicí příkaz ani připojení k cizí skupině nesmí obejít kontrolu přihlášení a oprávnění. V pozorovatelském světě nelze utrácet. |
| Denní příděl | První návštěva připíše 100. Opakované a souběžné přihlášení v témže dni zůstatek nezvýší. Po týdenní nepřítomnosti další návštěva zvýší zůstatek na 200. |
| Dvě okna a dva světy | Při 30 dostupných kreditech a dvou souběžných požadavcích za 20 uspěje nejvýše jeden. Stokrát zopakovaný shodný klíč vyvolá nejvýše jednu rezervaci, jednu útratu a jednu kořenovou událost. |
| Přes půlnoc | V 00:01 při první návštěvě přibude dalších 100 ke včerejšímu zůstatku. Opakování téhož přídělu nesmí založit další záznam. |
| Rozpočtový zásah | Při běžných příjmech 200 miliard je dopad 50 bazických bodů přesně jedna miliarda. Vyzkoušej oba směry v oddělených bězích, výpočet salda a následnou reakci vlády. |
| Dočasný účinek | Základ 70, bonus 2 a pozdější změna základu na 75 dávají během účinku 77 a po skončení 75. Ověř uložení a načtení uprostřed účinku i horní mez 100. |
| Vyvolaná pohroma | Jedno potvrzení vytvoří jednu způsobilou událost, nikoli další los. Bez vhodného regionu, při kolizi s přirozenou pohromou nebo po zániku cíle se nic neutratí. |
| Obnova | Simuluj pád před rezervací, po ní, před potvrzením účinku a po něm před doručením zprávy. Po restartu se nesmí objevit účinek bez útraty ani útrata bez účinku. Export hry neobsahuje přihlašovací data. Větvení nevrací kredity. |
| Nezávislost hodin | Uběhnutí 365 herních dní během jednoho skutečného dne nezaloží nový příděl. Přechod skutečné půlnoci v pauze jej naopak založí při prvním použití účtu. |

Pro M7 předej nasazení přihlášení, správu přístupů a testy izolace účtů. Pro M8 předej i verzovaný katalog zásahů, validátor proti katalogu událostí, migrace, testy souběhu proti skutečnému souboru SQLite v režimu WAL a postup kontroly a uvolnění nevyřízených rezervací. Znovu spusť lokální M0–M6 s vypnutými účty a ověř, že nepotřebuje připojení k hostované službě.

</details>


---

## Implementation notes

The original Czech brief ends above. Keep this section in English and update it after each implementation milestone. Record the relevant section of the brief, what runs in the application, the verification performed and any remaining limits. Keep the delivery plan in [Implementation status and roadmap](STATUS.md).

### 2026-12-07 · Observer app and monthly economic accounts

| Brief sections | Implemented and verified | Remaining coverage |
| --- | --- | --- |
| §§1–3, §6.3 · Local observer flow | The app starts on 1 January 2000. It has six time speeds, pause, day and month controls, and saved dates in SQLite. The global atlas includes political, physical and combined views, thematic map colors and all 14 Czech first-level regions, including Prague. The fictional laboratory runs three countries and a shared currency. | The global atlas uses modern geography. Its Earth scenario simulates Czechia, Germany and Norway with illustrative inputs. The complete historical registry, dated flags and remaining terrain overlays are pending. |
| §§4.2.2–4.2.7, §5 · Monthly settlement and energy | The model records industry and private-service employment, hours and output. It reconciles production and expenditure GDP, capital and inventory changes, energy deliveries, taxes, government purchases, transfers, borrowing and cash. The Economy panel shows the accounts. The energy comparison shows the effect on both sectors against the same scenario with normal deliveries. | Economic parameters remain illustrative. Food and tourism trade, transport capacity and more detailed public-service dynamics are pending. |
| §§4.1, 4.3.1, 4.7 · Politics and reference rules | Elections and government support run in the world. The supplied 60 event definitions are validated. Civic accounting and the two-region battle replay run as isolated fixture checks. | Live civic events, diplomacy and conflict simulation still need integration. |
| §§6.6, 9 · Persistence and checks | The current suite has 26 .NET tests, including all 11 supplied reference scenarios, two-year accounting checks for both worlds and compatibility with earlier SQLite saves. Two Playwright flows cover region selection, the accounts panel, causal dispatches, history and synchronization across browser tabs. | Full historical calibration, persistent alternative branches and performance verification at global simulation scale are pending. |

The next M1 task is cross-border food trade. The roadmap records the acceptance checks for domestic demand priority, route capacity, stock balances and purchasing power. [Implementation status and roadmap](STATUS.md)


### 2026-12-07 · Food trade and harvest shortfall

Implemented §§4.2.2, 4.2.4, 4.2.6 and 4.2.9 for a first food market in the fictional laboratory. Three regions trade aggregate food in one abstract unit. Monthly settlement reserves domestic needs first, respects route capacity, books both ends at the same USD price and carries remaining stocks forward. The Food panel shows actual purchases, stocks, prices and deliveries. The paired harvest comparison verifies the mechanism. Archived months retain their settled routes and causal dispatches.

In the August 2000 scenario, Highlands meets its domestic needs before sharing scarce exports. Imports cover **25%** of demand in Lydia's Capital Shore and **15%** in Vesper's East Cape. With a normal harvest, coverage is **100%** and **60%** respectively because East Cape's route still has a capacity limit. Checks cover stock and monetary reconciliation over 24 months, route ordering, the unchanged capacity bottleneck, and the saved history shown in the browser.

The demonstration uses illustrative prices and direct routes. Cross-border tourism, freight costs, spoilage and a wider historical market remain future stages. See [Implementation status and roadmap](STATUS.md).

Release verification passed 32 .NET tests and three browser flows. Game-engine measurements are recorded in [Performance](PERFORMANCE.md).


### 2026-12-07 · Tourism and passenger-route capacity

Implemented a first observer version of §4.2.12 and the capacity fixture in §5. The laboratory has two destinations with distinct seasons and three passenger connections. Domestic and international overnight bookings and day visits share route and service capacity. Overnight stays also use bed-nights. Exchange rates, destination prices and the origin household budget affect demand and fulfilled bookings.

The July air restriction cuts capacity from 800 to 200 seats. The Tourism panel compares the restricted route with normal capacity and links the destination's lower arrivals to the original restriction. Passenger markers on the map are separate from cargo markers. The four tourism indicators cover overnight stays per resident, occupancy, international receipts per resident and the direct share of gross value added.

Both ends of each journey record the same USD settlement value. Regional accounts separate domestic visits from international receipts, include destination sales tax, and count visitor services once. The supplied 3,000-bed-night case passes with 600 foreign and 400 domestic guests. The Release checks passed 38 .NET tests and four browser flows.

The fictional model groups visitor purchases into one local service basket and does not model fares. Education and healthcare availability are the next planned additions. [Implementation status and roadmap](STATUS.md)


### 2026-12-07 · Education and healthcare access

Implemented the initial regional education and healthcare calculations from §4.4 and the capacity examples in §5. Both services track funded units, physical capacity, staffing, demand and delivered units. The September intake is an annual record. Healthcare is settled every month and uses spare capacity in neighbouring domestic regions through bounded referral links.

In Industrial Valley, 8,800 applicants are admitted with the staffing shortage versus 9,500 at the usual staffing level. An increase to 10,500 physical places leaves the 8,800 staffing limit in place. The healthcare scenario starts with 9,000 local treatments. The usual connection allows 400 referrals and the restricted connection allows 100. Resident coverage falls from 94% to 91%. Capital Shore's remaining provider capacity rises from 200 to 500 treatment units.

The Services panel separates delivered treatments by residence and provider, displays the two paired replays and traces each observed disruption from a saved month to its cause. Both indicators are available on the map. Tests check the intake limit, the referral allocation, two years of financial and treatment reconciliation, and saved history.

The demo uses one annual school intake and one aggregated monthly treatment category. Funded units are calibrated inputs. Funding changes, qualifications and health outcomes are future work. The next step is civil port and airport capacity. [Implementation status and roadmap](STATUS.md)

Release verification passed 44 .NET tests and five browser flows. Engine measurements are recorded in [Performance](PERFORMANCE.md).


### 2026-12-07 · Civil ports and airports

Implemented the initial civilian terminal layer from §§3 and 6.15 and the aggregate transport flows in §5. The laboratory has eight fictional ports and airports in six regions. Existing energy, staple-food and passenger routes connect to the terminals. Handling is shared within each traffic type and requires capacity at both ends. Cargo that cannot ship stays with the origin. Passengers who cannot depart do not pay for a visit.

The December North Coast Port restriction cuts monthly energy capacity from 76 to 38 units. Shipments to Industrial Valley fall from 60 to 30 and shipments to West Bay fall from 16 to 8. Additional tests cover destination bottlenecks, returned food supply and the effect of an airport cap on visits and their expenditure. Saved months retain capacity, throughput and the link from affected movements to their cause.

The Terminals panel shows capacity and use by traffic type. The map separates civil ports and airports from representative ships and aircraft. Motion is limited to live playback and respects reduced-motion settings. The terminal layer uses fictional inputs. Passenger fares, historical calibration and rerouting through intermediate terminals remain future work. [Implementation status and roadmap](STATUS.md)

Release verification passed 50 .NET tests and six browser flows. Engine measurements are recorded in [Performance](PERFORMANCE.md).

### 2026-12-07 · Historical transport infrastructure

Added a sourced 2000 transport layer to the Earth atlas. It includes nine ports, eight airports, three rail sites and two canals. Hamburg is marked at Burchardkai, Singapore at Tanjong Pagar and Hong Kong International Airport at Chek Lap Kok. The details panel links to the sources and shows recorded 2000 container vessel calls for the nine ports. The same reference layer is available while inspecting saved dates.

The historical catalog is independent of the economic regions and covers sites outside the three modeled countries. The fictional terminal capacity scenario runs as a dedicated regression fixture. To connect historical sites to simulation settlement, the model still needs evidence for the corresponding route topology, traffic and capacity inputs.


### 2026-12-07 · Global atlas and historical elections

Made the Earth atlas the sole public scenario and moved the laboratory to test fixtures. The atlas fills the viewport, covers 258 Natural Earth country and territory units, and uses 4,596 subdivisions with exterior edges shared by the national outlines. Each national unit has a unique political color. Country lookup exposes year-2000 World Bank observations where available. The map remains based on modern reference geography.

Czechia, Germany and Norway now start with documented parliamentary terms and polling dates. Elections run on their own daily calendar. A scheduled term amendment changes the projected election at the date the law takes effect. Earlier snapshots retain their electoral state. Live economic and political simulation currently covers the three existing countries.

### 2026-12-07 · Territory labels and incompatible saves

Country and regional names are rendered as map text inside their polygons. Preparation fits both single-line and balanced two-line names, checks country and subdivision boundaries and holes, and prefers readable angles. Labels grow with zoom and smaller names appear once there is room.

Development saves are replaced when their generation or ordered territorial layout no longer matches the scenario. The previous branch history is discarded in the same transaction that writes the new starting snapshot. The Earth scenario starts again on 1 January 2000 after an incompatible change.

### 2026-12-07 · Worldwide live features and current-state panels

Expanded the public scenario to all 258 atlas territories and 4,603 modeled regions. Each uses the existing national and regional economy, tax, employment and energy mechanics. Documented historical observations seed the model where they are available. Estimates fill missing inputs, and electoral calendars require verified rules.

The political atlas uses a distinct color for each country and prioritizes contrast across shared borders. The application displays the current selected date’s values. Data attribution stays in the repository. The public UI and API omit tax projections and counterfactual comparisons.

The new global scenario replaces incompatible local saves and begins on 1 January 2000. Selected financial details and compressed SQLite snapshots keep the wider model practical.

### 2026-12-07 · Continuous map panning

Enabled horizontal world wrapping in the Mercator atlas. Country and region layers repeat across the antimeridian and remain selectable. Map markers follow the visible copy, and transport lines and markers cross the antimeridian along the shorter longitude span.

### 2026-12-07 · Annual snapshots

The archive records one snapshot on 1 January each simulation year. Database migration 2 clears earlier snapshots once and preserves the live run, dispatches and command history. The live run continues to persist as simulation time advances.

### 2026-12-07 · Year-2000 country statistics

Calibrated the opening statistics of all 258 countries and territories from historical indicators and documented estimates. The simulation keeps national employment, purchasing power and satisfaction baselines when settling subsequent months. Generation 2 starts a fresh world and applies these baselines from 1 January 2000. The interface uses the short GDP per capita label.

### 2026-12-07 · Sovereign political atlas

The political atlas and world scenario now share one list of 195 sovereign country profiles. Assigned territories appear as regions, including Greenland under Denmark, the British bases under the United Kingdom and the UN Buffer Zone under Cyprus. Neutral geography remains visible without a country profile. Generation 3 starts on 1 January 2000 with the revised territorial model.

### 2026-12-07 · Consolidated regional geography

Slovenia and Latvia each have six game regions based on statistical geography. Other small countries with dense subdivisions use larger groups joined along shared edges or by proximity across water. The map and scenario use the same crosswalk. National borders, population and additive economic totals carry through the consolidation. Generation 4 starts on 1 January 2000 with 3,743 model regions.


### 2026-12-07 · Legislative and presidential calendars

Extended the historical legislative registry to seven countries with the United States and Mexico. Added separate presidential calendars, January 2000 officeholders, term limits and polling-to-inauguration transitions for Brazil, Mexico and the United States. The observer distinguishes the first recorded polling date from later projections and shows the current officeholder. Saved runs derive any missing calendars in place. The data catalog and data notes document the laws and opening observations.


### 2026-12-07 · Parliamentary governments and leadership

Extended the historical legislative registry to nine countries with Sweden and the United Kingdom. Added the January 2000 heads of government, heads of state and governing parties of Czechia, Germany, Sweden and the United Kingdom. Lower-house elections can change the government. Czech and German heads of state have a separate term calendar. Current officeholders appear in country details and saved snapshots. Legacy runs recover missing cabinet history from recorded election dispatches.


### 2026-12-07 · Widespread competitive elections and candidates

Expanded legislative calendars to 100 countries, including all 83 opening democracies, and separate presidential calendars to 18 countries. Added shared calendar rules and a generic four-year model for gaps. Party and candidate lists cover 63 countries, including verified nominees through 2026. The simulation resolves the winning party and candidate, preserves presidential results through inauguration, and supplies upcoming ballots for the selected country. Static election records are shared by the scenario and saved worlds retain political state.


### 2026-12-07 · Dated presidential electoral reforms

The simulation applies executive amendments from their effective dates, preserves sitting terms when mandated, and fixes the winner, term length and handover date when a presidential poll is resolved. Added the French five-year term and consecutive term limit, the Romanian direct presidential calendar and five-year reform, and the Brazilian inauguration change beginning with the 2026 contest. The observer displays a different next term length when an enacted law changes it. Legacy games retain their run and saved political outcomes. The data notes record sources and projection rules.


### 2026-12-07 · Electoral autocracies, leaders and global infrastructure

Added legislative calendars for all 57 opening electoral autocracies and separate presidential elections in Russia, Belarus, Iran and Ukraine. Added opening leadership profiles. The autonomous world now uses internal identifiers for later appointments and displays only political affiliations. Expanded the atlas to 500 airports, 500 ports, 500 rail sites and 96 canals with historical input records. Energy and transport layers are available in a single map disclosure. Infrastructure markers appear at regional zoom and preserve the map view at world scale. The observer displays site names, locations and available call counts. Saved games keep their established run and archive.


### 2026-12-08 · Lower-house seats and cabinet formation

Added recorded opening seat distributions for 73 countries and calibrated the simulation with 500 later election records. Legislative results allocate the full chamber, while a cabinet election can lead to single-party, coalition or minority government. Appointments take place after the poll and carry across saves. The observer displays seat counts, the majority threshold, current government seats and pending appointments. Older saves recover a chamber without changing their recorded officeholders.

### 2026-12-08 · Global chambers and public political affiliations

Added 114 opening chambers and 151 further election references. The observer displays seat counts for appointed and indirect bodies, political affiliations for officeholders and ballots, and round infrastructure markers. Saved election reports use the same affiliation labels as new reports. The party and candidate identities used for eligibility remain in the simulation.

### 2026-12-08 · Historical legislative openings

Eight legislatures now convene on their historical dates and receive the documented opening composition. Pakistan and the Comoros continue into sourced legislative election cycles. The observer shows scheduled sittings, current seats and the convening dispatch. Older saves reconstruct active chambers without replaying political events.

### 2026-12-08 · Public safety and civic life in the live world

The observer now shows monthly national incidence estimates, reports, recorded offences, police and court queues, confidence and civic issue timelines. Regional energy disruptions can lead to petitions, peaceful participation and funded commitments. Scenario inputs support reporting reform and verified episodes, including strike overlap accounting. The implementation status retains the remaining M2 political and calibration work.

### 2026-12-08 · Atlas selection, compact regions and rivers

Political map selection preserves the camera. Country names use their fitted interior placements. Kosovo, Western Sahara and eleven other territories have map and directory profiles. Greater London is one game region, the Dominican Republic has five, and Uganda has four. Other dense clusters merge across shared borders. The Earth atlas now has 3,465 model regions and 500 rivers with five levels of zoom detail. Save generation 5 opens a compatible world on 1 January 2000.

### 2026-12-08 · Territorial governments

The simulation runs territorial governments and budgets for Kosovo under UNMIK, Taiwan, the Cook Islands, Niue and Western Sahara under the Sahrawi administration. Kosovo has a dated provisional assembly, Taiwan elects its president separately, and the Cook Islands and Niue keep their own legislatures and share New Zealand's currency. The Siachen glacier and two Caribbean banks use the existing regional profiles that administer them. Five unpopulated or treaty-governed geographic areas remain selectable and use a contrasting land fill. Save generation 6 starts on 1 January 2000 with 200 governments and 3,470 model regions.

### 2026-12-08 · Consistent map asset caching

The atlas directory, political polygons, regional boundaries and labels share a content-derived revision in their request URLs. The app document is revalidated on navigation. A browser with cached country polygons from an older atlas loads the matching country and region layers on the next visit.

### 2026-12-08 · Confidence and supply

The simulation records outside parties that provide parliamentary confidence and supply. The observer shows cabinet seats, the combined support total and any agreement planned for a new government. New Zealand starts with Green support for the Labour–Alliance government. The 2002 election can lead to the documented Labour–Progressive cabinet and United Future agreement when the simulated seats sustain it. Agreement dates and status are kept in saves.

### 2026-12-08 · Exceptional early elections

A parliamentary motion may bring an election forward when the current government proposes it and enough seats support it. The 2017 United Kingdom motion is the first modeled exception. The approved poll appears separately in the observer, survives a restart and can lead to the June 2017 confidence and supply agreement. If the motion fails or its sponsor is out of office, the regular election schedule continues.

### 2026-12-08 · Political profiles, institutional transitions and electoral continuity

The observer has political profiles, twelve map axes, regional preferences and ballot counts, coalition priorities, sector ownership and service financing. The engine executes dated reforms, including two stateless arrangements and state restoration in the headless fixture. Cabinet confidence can be withdrawn or lost by a parliamentary vote. Exceptional events include a caretaker appointment, an annulled poll and rerun, chamber replacement, a presidential runoff and dynastic succession. The public safety view links mapped civic episodes to their reports. The reference scenarios can now run directly in the CLI. Historical calibration and expanded scenario coverage follow the milestone boundaries described in the original specification.

### 2026-12-08 · Historical institutional practice

The opening simulation applies 1999 V-Dem estimates to political competition, civil liberties, direct popular voting and executive checks where the source has matching data. The extract covers 173 of 200 governments and supports the executive-checks composite for 167. Local coverage reporting lists the inputs and published uncertainty ranges. Unreformed saves can adopt the new practice baseline. A narrow regional reform changes decentralization without overwriting the other calibrated axes. [V-Dem Country-Year Core v16](https://doi.org/10.23696/vdemds26)

### 2026-12-09 · M3 historical opening world

The opening world now has 198 live governments and 3,470 regions. The federal and regional assignments for Yugoslavia, Southern Sudan, Kosovo and East Timor follow the period setup. The game uses local opening flags, historical currency assignments and an independent authority where the scenario departs from historical foreign tender. Regional terrain and access affect estimated freight capacity. The Profile tab shows national religion, opening organizations and public treaty status. The offline M3 audit checks the atlas, flag assets, monetary areas and first monthly accounts. [M3 implementation, rebuilding and historical verification gaps](M3.md)

### 2026-12-09 · Opening Czech subdivisions and Canadian regional flags

The Czech atlas reverses the 28 municipal transfers enacted for January 2005. The import identifies municipalities by registry code, checks historical ownership and preserves the exact national exterior. Canada has verified opening flags for its ten provinces and three territories. Territory details display these flags. The offline audit reconciles the flag artwork and atlas assignments and records the reconstructed Czech regions. The update uses the existing save generation. [M3 data and reproduction](M3.md)

### 2026-12-09 · Archived Czech cadastral transfers

The Czech atlas reverses all 21 interregional cadastral transfers listed in Section 7 of Act 15/2015. The four December 2015 RÚIAN snapshots supply original shapes for Brdy, Březina, Hradiště and Libavá, including units absent from the current register. The importer checks ownership and exterior topology. The offline report checks the eight revised regional geometries against catalog hashes, and the map regression check exercises all 21 archived reference points. Save generation 7 and the existing opening accounts remain compatible. [Historical map sources and reproduction](M3.md#rebuild)

### 2026-12-09 · Offline physical maps, regional flags and treaty status

The physical map loads offline climate and land-cover tiles. Regional and national profiles show the aggregate categories. The opening climatology uses 1961–1990 observations and the land-cover layer uses the 1999 release. The coverage audit checks 170 tile hashes, sampling quality and missing grid coverage. Public treaty status includes dated CTBT deposits and the three nuclear-free zone treaties in force at opening.

Australia's six states, Australian Capital Territory, Northern Territory and Norfolk Island have verified opening flag assignments. Five existing regional designs have additional legal evidence. The audit includes the documented absence of a separate official flag in five Australian territories and 193 descriptions from the 1999 CIA World Factbook for offline comparison. The milestone still has open historical boundary, flag, transport and institutional verification. [Rebuild instructions and historical verification gaps](M3.md)

The island polygon labeled Wake Island in the South China Sea is Lawak Island under Philippine administration. The atlas and accounts now assign it to the Philippines with disputed status and a stable region ID. The ownership and currency change starts save generation 8. [Lawak's opening administration](M3.md)

The infrastructure catalog uses 1999 ICAO passenger or aircraft movement counts at 39 airports and UNCTAD container throughput at 20 ports. It includes 12 major airports previously missing from the city-level network, including O'Hare, Haneda, Gatwick and Narita, and six additional large ports. Updated names and coordinates use the opening facilities. The revised network recalibrates access in 43 regions. [Civil transport sources](DATA.md#historical-transport-infrastructure)

The offline report compares twelve opening variables against period references for all 198 governments. It records source series, opening values, observed references and quality per variable, including unavailable values and differences from the modeled opening. [Opening statistical comparison](M3.md#rebuild)

The flag audit also compares 193 national game symbols against the archived 2000 CIA World Factbook. The sprite converter preserves inherited fill and stroke attributes. This restores the golden Soyombo on the Mongolian flag. Saint Lucia uses its 1979–2002 flag. [Flag artwork comparison and rebuild](M3.md#rebuild)

The opening population uses the JRC GHS-POP grid for regional shares in 3,316 regions. The offline comparison records samples for 3,466 of 3,470 regions and lists the source and uncertainty of local benchmarks. Australian offshore dependencies, Clipperton and Baikonur no longer inherit the population of their administering country. Five previously unnamed island regions have dated names. The update starts save generation 9. [Regional population method and sources](M3.md#rebuild)

Opening profiles show 180 IMF exchange arrangement classifications and 18 descriptions from other sources. The Cuban and East Timorese profiles distinguish currencies in circulation from dated payment rules. The IMF and IBRD rosters record 182 and 181 members, including membership dates, and follow the dates of the boards' decisions on Yugoslav succession. [Opening monetary and institutional sources](M3.md#rebuild)

The offline flag catalog adds twelve U.S. states and the District of Columbia, including the opening variants for Georgia, Minnesota, Mississippi and Utah. [Historical flag sources and artwork](M3.md#rebuild)

National population, land area, economic output and stocks now use the same regional membership in the atlas, historical comparison and simulation. The startup audit reconciles all 198 country records and the browser suite checks live and archived totals. [Aggregation rules](DATA.md#preparing-the-global-scenario)

The period transport catalog now carries published measurements for 169 airports, cargo tonnage for 99 ports and container throughput for 28 ports. Separate measures keep total passengers, passenger boardings and aircraft movements comparable to their published definitions. The map adds ten recorded period locations. Measurement provenance and quality flags remain in the offline audit. [Historical transport inputs](DATA.md#historical-transport-infrastructure)

The institutional opening catalog covers 17 organizations. The UN, WTO, OAS and OECD carry dated opening rosters, and the OSCE and OPEC use period memberships. The game shows documented participation restrictions. The NPT audit now records all 187 entries in the contemporary total and preserves qualified succession and withdrawal positions. [Opening memberships and treaty evidence](M3.md#rebuild)

The opening profile records 197 documented monetary authority situations and 16 separately documented banknote issuers. It distinguishes Singapore’s monetary authority from its note board and records the historical euro alongside period cash in Monaco, San Marino and Vatican City. The opening valuation and existing saves use the same currency definitions. [Opening monetary evidence](M3.md#rebuild)

The opening economy uses published 2000 census shares for 47 Japanese prefectures and 51 U.S. jurisdictions. Regional population, workforce, opening output and modeled energy demand use the calibrated distribution. Save generation 10 starts on 1 January 2000 with the revised opening values. [Census sources and calibration](M3.md#rebuild)

### 2026-12-10 · German opening population

The opening economy uses official year-end 1999 population shares for all 16 German Länder. The allocation preserves the national opening estimate and recalibrates regional workforce, output and modeled energy demand. The offline audit checks the published estimates alongside the two census groups. Save generation 12 starts on 1 January 2000 with the revised opening values. [Population sources and calibration](M3.md#rebuild)

### 2026-12-10 · M0 atlas layers and Crimea at the opening

The physical atlas includes zoom-dependent landscape and hydrographic names and detailed lakes. The optional settlements layer opens the administrative region at a named point. The physical view can hide political borders and names independently. The layer controls leave time and territory selection in place. [Map sources and rebuild](DATA.md#landscape-and-settlement-layers)

Crimea and Sevastopol open as Ukrainian regions in the map, atlas directory and economy. The national polygons use the original shared exterior edges, and the two regions have hryvnia accounts. Save generation 13 applies the corrected opening state. [Constitution of Ukraine, Articles 133–134](https://unece.org/fileadmin/DAM/hlm/prgm/cph/experts/ukraine/ukr.constitution.e.pdf#page=42)
