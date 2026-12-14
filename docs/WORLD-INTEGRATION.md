# Přenos laboratorních pravidel do World 2000

Veřejný svět používá vlastní země, instituce, rozpočty a dopravní síť. Testovací světy dál ověřují přesné vstupy, například předem určený den výpadku. Tento přehled popisuje, co je dostupné v běžném světě. Nové koeficienty jsou **herní odhady**. Historické kalendáře, názvy představitelů a doložené objemy zůstávají oddělené od modelových událostí.

## Jak jsou pokryty jednotlivé oblasti

| Oblast auditu | Chování ve World 2000 |
| --- | --- |
| 1. Přezkum voleb | V hluboké krizi s nízkou důvěrou v soudy a vysokou korupcí může být vyhlášen předběžný výsledek. Po týdenním přezkumu následuje při zjištění nesrovnalostí nové hlasování za 60 dnů. Opakovaná volba se stejnou cestou znovu neruší. |
| 2. Pozastavení parlamentu | Nejméně čtyřměsíční krize při slabé kontrole výkonné moci, velmi nízké stabilitě a podpoře může přerušit činnost komory. Nová komora se volí za 90 dní. Načtení hry neobnoví původní komoru předčasně. |
| 3. Odvolání podpory | Při nízké podpoře vlády po nejméně dvou měsících krize mohou strany vypovědět dohodu o důvěře a rozpočtu. Existující parlamentní kontrola znovu spočítá většinu. |
| 4. Výpadek státní správy | Po nejméně šesti měsících hluboké krize musí být současně velmi nízká bezpečnost, správní kapacita, stabilita a podpora. Podle ekonomických pravidel začnou základní služby zajišťovat místní komunity nebo smluvní poskytovatelé. Dluh zůstává evidován. Nejprve po šesti měsících může zlepšení bezpečnosti nebo důvěry v policii a soudy obnovit původní pravidla a výběr daní. |
| 5. Sankce | Rozhodnutí třetí země nebo dlouhý aktivní mezistátní konflikt mohou omezit existující komerční trasu. Opatření se schválí, vstoupí v platnost, přezkoumá a skončí. Potravinová pomoc zůstává oddělená. |
| 6. Obchodní spory | U omezení komerčních dodávek potravin mezi členy WTO může vzniknout případ s konzultací, panelem, nápravou a ověřením plnění. Historické případy mají vlastní identifikátory. Panel sleduje rozdíl v dodávkách proti přepočtu bez konkrétního opatření. |
| 7. Obnova | Ze zahraničních grantů lze proplatit již dokončené opravy. Částka se odečítá od prostředků na školství a zdravotnictví a snižuje potřebu investičního úvěru. |
| 8. Migrace | Národní limit se uplatní společně pro běžné přeshraniční trasy, dopočet migračního salda a přeshraniční přesuny uprchlíků. Vnitřní stěhování ho nečerpá. Výsledek je vidět u země v přehledu migrace. |
| 9. Banky | Při nedostatku peněz na výběry mohou banky zpeněžit část volných aktiv. Diskont snižuje vlastní kapitál, zastavená aktiva jsou vyloučena. |
| 10. Personální správa | Schvalování nového vedení je rozloženo v čase podle země. Lednové přezkoumání mezd smí změnit zařazení volného personálu v mezích jeho stávajícího počtu. |
| 11. Humanitární nouze | Během probíhajících diplomatických konzultací může doložená regionální fronta čekatelů na ošetření vyvolat zdravotní nouzi. Promítne se do pomoci, obnovy, demografie a mezinárodní ekonomiky. Samotné napětí nevytváří ztráty. Za mezistátní války se může objevit mimořádně vzácná zpráva o jaderném bombardování, pokud přímo jaderný účastník prochází dlouhodobou politickou krizí a zároveň vážnými hospodářskými nebo společenskými potížemi. Simulace losuje jednou měsíčně pro celý svět s herní pravděpodobností 0,01 % a zprávu připustí nejvýše jednou za danou válku. Zahájí mezinárodní jednání, naruší trhy a oběma stranám dočasně zvýší poptávku po zdravotní péči. Počáteční navýšení o 10 % během roku lineárně odezní. |
| 12. Likvidita a kapitál | Všech 198 výchozích zemí používá existující model úvěrů centrální banky a automatické státní kapitálové pomoci. |
| 13. Zahraniční pobyt | Stávající registr stanovišť eviduje dohody, dobu trvání, hostitelské poplatky a ukončení. |
| 14. Vybavení | Historický svět zachovává vlastní agregované účetnictví. Fiktivní seznamy se nekopírují do historických dat. |
| 15. Školství a péče | Zdravotní zátěž a škody z poslední uzávěrky mohou snížit počet dostupných učitelů při zápisu a kapacitu vazeb mezi pacienty a poskytovateli. |
| 16. Cestovní ruch | Stejné místní problémy mohou omezit více spojů najednou. Počet ztracených návštěv se porovnává se stejným měsícem bez omezení. |
| 17. Sklizeň | Hlavní svět už používá počasí, sezónní výpadky a společnou jednotku potravin. |
| 18. Volební obvody | Zachována jsou národní pravidla a regionální aproximace obvodů. Přesná mapa všech skutečných volebních obvodů není součástí tohoto modelu. |

## Využití uložených podkladů k 14. prosinci 2026

| Oblast | Co se počítá v běžném světě | Co zůstává odhadem |
| --- | --- | --- |
| [Jídlo a pomoc](calibration/potravinova-energie.md) | Sklizeň ve 12 statistických oblastech Česka a Slovenska, 20 obchodních směrů a podmíněná pomoc pěti africkým zemím. | Rozdělení uvnitř oblastí a průchodnost tras. Peněžní příspěvek sám nevytvoří zásobu jídla. |
| [Průmysl a obchod](../scripts/calibrate-industrial-accounts.mjs) | Odvětvové účty Česka, Německa a Japonska, 21 vazeb mezi vstupy a výrobou, skladba osmi obchodních tras a sezónnost čtyř z nich. | Podrobnější členění výroby bez přímého měření a reakce výroby na nedostatek vstupů. |
| [Obyvatelstvo a služby](../scripts/prepare-civil-calibration-2000.mjs) | Pohyb mezi Českem a Slovenskem, pracovní mobilita do Německa, obsazenost bydlení, věkové sazby, školství, nemocnice, vodní služby a pražská doprava. | Rozdělení národních toků do regionů, dostupná místa v bytech a vliv veřejné dopravy na jízdy autem. |
| Životní podmínky | EVS určuje výchozí spokojenost v Česku a na Slovensku. Japonské průzkumy JGSS vstupují do hodnocení po skončení příslušného šetření. | Číselné váhy a rozdíly mezi místy bez samostatného měření. |
| [Instituce a bezpečnost](calibration/ostrovni-ustavy-a-klima.md) | Deset kalendářů používá ústavní pravidla. V Palau jsou oddělené volby prezidenta a sněmovny. Třináct správ odhaduje oběti uvnitř měsíčního počtu násilných skutků. | Podrobnosti nominací a počet obětí na skutek. |
| [Energie](ENERGY.md) a [podnebí](calibration/ostrovni-ustavy-a-klima.md) | Kanadské podíly odběru se mění po měsících. Všechny regiony mají vstup do výpočtu sucha. | Opakování sezónnosti po roce 2000 a klimatická třída čtyř malých ostrovů. |
| [Územní profily](M3.md) | Převody správních pravomocí na Západním břehu a změny stavu českých krajských vlajek se vyhodnocují k datu pohledu. Východní Timor má seznam třinácti obvodů. | Rozloha oblastí A a B. Neúplný popis hranic nestačí pro změnu geometrie mapy. |

[Evidence jednotlivých dávek](../data/research/PROGRESS.tsv) rozlišuje použité hodnoty, prameny a zbývající mezery. Úspěšná měsíční uzávěrka ověřuje návaznost výpočtů. Sama nedokládá historickou přesnost odhadů.

## Zdroje a meze odhadů

Podkladem jsou [výchozí katalogy](DATA.md), [přehled již zpracovaných podkladů](../data/research/PROGRESS.tsv) a zaznamenaný stav simulace. Pro volby a instituce se používají profily a kalendáře zemí, pro obchod časově platné členství ve WTO a síť toků, pro migraci výchozí populace a roční saldo WDI SM.POP.NETM. Rozvahy, počty pracovníků a kapacity se přebírají z ekonomických a regionálních účtů. Níže uvedené odhady nemají status pozorovaných národních pravidel.

- U přezkumu voleb je herní pravděpodobnost 15 % pouze u hlasování, která už splňují podmínky institucionální krize. Výběr je reprodukovatelný podle země a dne hlasování.
- Omezení obchodu zasáhne 20 % komerční kapacity od osmého dne po rozhodnutí. Přezkum je po třech měsících, běžný konec po osmnácti měsících. Modelový přepočet náhradního nákupu používá přirážku 12 %. Skutečné případy WTO mají nadále vlastní časovou řadu.
- Na dokončené opravy lze použít nejvýše čtvrtinu právě převáděné dotační pomoci. Stejnou opravu lze uhradit jen do výše částky, která ještě nebyla proplacena.
- Měsíční migrační limit vychází z 0,045 až 0,135 % obyvatel podle otevřenosti země a desetiny kladného ročního salda. Nízká zaměstnanost a poškození bydlení ho snižují. Výslovný limit scénáře má přednost.
- Při výběrech lze prodat nejvýše čtvrtinu ostatních aktiv, pouze do hodnoty nezastavené části. Ztráta z prodeje je 4 až 25 % podle tlaku na vklady.
- Omezení služeb nastává při zdravotní zátěži alespoň 0,30 nebo škodách alespoň 4 %. Dopravní kapacita se může snížit až o 80 %, dostupný školní personál až o 28 %. Vždy se používá poslední zveřejněný měsíc.
- Doba výkonu funkce ve vedení je přibližně čtyřletá. Výchozí fáze se mezi zeměmi liší. Přesuny mezi odděleními omezují rozpočet, počet dosud nepřidělených lidí a strop 0,5 % personálu předávajícího oddělení.
- Zdravotní nouze vyžaduje současně nejméně 100 čekajících a alespoň jednoho čekajícího na 10 tisíc obyvatel zasaženého regionu. Nasčítané následky se postupně zmírňují. Jde o zatížení existující péče, které není důkazem konkrétní příčiny.

## Ověření

[Integrační testy World 2000](../tests/WorldSim.Tests/WorldIntegrationTests.cs) používají veřejný scénář po načtení všech katalogů. U vzácných situací cíleně mění vstupní stav v paměti. Testy ověřují mimo jiné souběh obchodních případů, uzavírání přezkumů, pozastavení výběru daní, zachování rozvahy a omezení grantů. Spouštějí se jako součást běžné sady .NET.

### Kontrolní běh od ledna 2000 do ledna 2005

Ve výchozím světě se zapnutými šoky proběhlo 60 měsíčních uzávěrek. Z počátečních 198 zemí jich na konci bylo 199. V každé uzávěrce měla každá země vypočtený limit, který součet přeshraničních příchodů nepřekročil. Počet obyvatel byl ve všech zemích kladný. Na každé roční hranici se vytvořila nová instance simulace.

| Pozorování v tomto běhu | Počet |
| --- | ---: |
| Sankce schválené a uvedené v platnost | 10 |
| Přezkumy trvání sankcí | 10 |
| Ukončená opatření | 8 |
| Dokončené kontroly nápravy obchodního sporu | 4 |
| Platby na opravy | 26 |
| Prodeje bankovních aktiv | 35 |
| Výpadky učitelů při zápisu | 50 |
| Záznamy o omezení osobních spojů podle místa odjezdu | 95 |
| Regionální záznamy o skutečném poklesu návštěvnosti kvůli omezení | 2 |

U zdravotní dopravy se vyskytlo 803 regionálních záznamů o snížení kapacity. Pouze v jednom regionálním měsíčním účtu skutečně klesl počet dokončených ošetření mimo bydliště. Účinek se počítá samostatně vůči variantě se stejnou poptávkou a původní propustností. Přezkumy voleb, zhroucení správy a nouzovou humanitární pomoc ověřují samostatné cílené testy. Jeden běh nestačí k určení dlouhodobých pravděpodobností.

## Zpravodajské služby

Ve World 2000 mají státy vlastní službu. Herní skóre tvoří z 45 % výkonnost státní správy, z 25 % vzdělání, z 15 % úroveň příjmů a z 15 % velikost ekonomiky. U ekonomických veličin se používá logaritmická stupnice. Do první publikace společenských ukazatelů slouží příjem na obyvatele i jako odhad dostupných kapacit. Při zániku státních institucí se služba zastaví. Skóre a síla účinků jsou návrhové hodnoty pro hru.

Po propadu mínění na −100 vzniká diplomatická krize. První den po jejím vzniku služby provedou mimořádné hodnocení. Krizi může ukončit zlepšení mínění. Při trvající krizi následuje rozhodnutí za dva až pět herních dnů. Podrobnosti jsou v [pravidlech zásahů](INTERVENTIONS.md).

Týdenní hodnocení vychází z aktuálního napětí ve sporech a ze vzájemných postojů. Může chybět i před válkou a může vzniknout při krizi, která se vyřeší mírově. Jistota se vztahuje ke zprávě. Nepoužívá se kalendář budoucích událostí. Neobnovená zpráva mizí po třech týdnech. Po vypuknutí války se dřívější varování zobrazuje nejvýše 30 dní. Druhý den měsíce lze získat odhad aktivity podle výdajů z uzavřeného národního účtu předchozího měsíce. Samotné výdaje nepotvrzují přesuny. Hlášení neobsahují jednotky ani jejich polohy.

Výměna probíhá mezi přímými členy platných obranných dohod. Spojenec může přispět vlastním posouzením situace ohroženého člena. Převzaté hlášení se dál nešíří. Při souběhu dohod se použije nejdůvěryhodnější a příjemce si pro danou dvojici zemí a typ zprávy ponechá jediné hodnocení za kolo. Již obdržená informace po odchodu z paktu doběhne bez dalších aktualizací od bývalého spojence.

Při důvěře alespoň 55 ze 100 aktivuje přímo dotčená země krizový plán civilního zdravotnictví. Pokud byl aktivní před vypuknutím války, během prvních 30 dnů zmírní aktuální výpadek léčebné kapacity o čtvrtinu. Pozdější souhrn aktivity může od následujícího dne zmírnit výpadek o desetinu. Plán se uplatní pouze u výpadku způsobeného stejnou krizí. Při shodné intenzitě dvou krizí v jednom regionu a dni platí nižší z obou úlev. Účinky se nesčítají, neovlivní už uzavřené dny, starší škody ani poptávku po péči. Zprávy a data aktivace jsou v národním přehledu armády a diplomacie. Starší uložené hry začínají bez zpětně vytvořených varování.
