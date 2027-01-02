# World 2000 bez předepsaného budoucího vývoje

V běžné hře připraví `AutonomousWorld.Open` pracovní kopii scénáře před sestavením jednotlivých částí enginu. Dříve vzniklé závazky a výchozí podmínky mohou být pro jednotlivé země různé. Katalogy zůstávají dostupné pro kontrolní pokusy. Přepínač CLI `--calibration historical` zpřístupní referenční řady a původní záznamy scénáře. Nevrací staré verze algoritmů. Režimy `no-migration` a `no-vitals` jsou také experimenty. Hra i výchozí CLI používají `free`.

Novější [kontrola ekonomických pravidel](economy.md) používá vlastní dvouletý panel. Dlouhodobá čísla níže popisují předchozí verzi.

## Výsledky kalibrace 2000–2025

Každý ze tří závěrečných běhů zahrnuje 9 497 dní a 3 470 regionů. Všechny prošly kontrolou enginu, kontrolou ročních panelů i rozkladem dovozu, pohybu rezerv a produkce. Srovnávací panel začíná se 198 zeměmi. Nové státy se promítají do světových součtů, nemají vlastní srovnatelnou řadu od roku 2000.

| Semeno | Obyvatel k 1. 1. 2026 | Zastoupeno v panelu 2025 | Měnové krize | Nové mezistátní války | Nové vnitrostátní války | Obnovené konflikty |
|---|---:|---:|---:|---:|---:|---:|
| 42 | 8 329 207 047 | 197 | 39 | 2 | 2 | 2 |
| 2000 | 8 323 629 107 | 197 | 57 | 0 | 2 | 2 |
| 2026 | 8 315 424 208 | 198 | 37 | 1 | 1 | 2 |

U TWN potvrdil engine ztrátu posledního regionu v bězích 42 a 2000. V panelu chybí od roku 2004, respektive 2020. Tři semena nestačí k určení pravděpodobnosti takové události. U všech běhů je četnost nových válek pod dolním orientačním pásmem projektu. Měnové krize, omezení úvěrů, platební selhání a vojenská převzetí moci jsou v pásmu.

### Ladění společných parametrů

Původní verze s referenčními daty dosáhla při semenu 2000 celkem 8 312 279 114 obyvatel. První běh bez pozdějších údajů dosáhl 7 855 572 019. Výpočet velikosti rodiny proto více zohledňuje výchozí věkovou strukturu a vzdělání. Při stejném semenu klesl medián absolutní odchylky populace od pozorování za rok 2025 ze 14,05 % na 10,71 %. Původní běh využívající budoucí pozorování měl 5,68 %. Jeho výsledek není nezávislou předpovědí.

Po odstranění historických šoků první běh zachytil jen jednu měnovou krizi. Dodatečná větev při nedostatku rezerv vyžaduje současný kurzový tlak a používá pro vznik a pokračování krize prahy 0,54 a 0,43. Při vysokém riziku tak může krize začít před státním bankrotem. Žádnému státu není předepsán konkrétní rok krize.

### Shoda s pozorováním za rok 2025

Tabulka uvádí medián ze tří mediánů absolutních odchylek zemí. Procentní body se u růstu vztahují k celé změně proti roku 2000. Pokrytí znamená počet porovnatelných zemí v jednom běhu.

| Ukazatel | Odchylka | Pokrytí |
|---|---:|---:|
| Počet obyvatel | 10,16 % | 193 |
| Inflace | 1,60 p. b. | 166 |
| Nezaměstnanost | 2,55 p. b. | 173 |
| Kumulativní růst reálného HDP | 43,50 p. b. | 179 |
| Produktivita | 22,45 % | 165 |
| Reálné příjmy | 18,99 % | 28 |
| Výroba elektřiny | 18,94 % | 88–89 |
| Měnový kurz | 21,02 % | 160 |
| Dovoz | 41,03 % | 134 |
| Vývoz | 50,35 % | 134 |
| Devizové rezervy | 61,23 % | 128 |

Srovnání po zemích ukazuje rozdílné směry odchylek populace. Medián vychází pro Čínu +8,44 %, USA −8,27 %, Česko −7,76 %, Etiopii −5,52 % a Fidži +16,21 %. U devizových rezerv činí medián podepsaných odchylek jednotlivých běhů přibližně −52 až −54 %. Další kalibrace by měla prověřit čisté devizové příjmy, vývoz a akumulaci rezerv společně.

V celém období je pro 37 ze 183 sledovaných ukazatelů v tabulce pokrytí dostupné alespoň jedno přímé porovnání. U ostatních jsou k dispozici interní kontroly, četnosti nebo popisné statistiky. V některých zemích kontrola nadále nachází shodné regionální hodnoty vzdělání a zdravotnictví. Rozsah kontrol neznamená, že byly všechny parametry samostatně odhadnuty z dat.

## Co rozhoduje v běžné hře

Čísla navazují na [pravidla simulace](../../SIMULATION-RULES.md).

| Bod | Mechanika | Podmínky a omezení |
|---|---|---|
| 1 | Výchozí rok | Odstranění pozdějších pozorování před interpolací, včetně demografie, historických měnových přechodů a budoucích soupisů techniky. |
| 2 | Dodávky energie | Porucha zdroje závisí na poškození a pokrytí spotřeby. Sdílený los platí pro jeho odběratele. Vývoz dále omezují domácí potřeba, sankce a průchodnost tras. |
| 3 | Úroda | Meteorologické oblasti sdílejí počasí přes hranice. Dopad na sklizeň se liší podle místních podmínek a zavlažování. Předem zadaný výpadek patří do experimentu. |
| 4 | Strany | Místo datovaných přestupů a předem přidělených mandátů se uplatní vývoj stran, příbuznost programů, podpora a pravidla volného mandátu. Po změně složení se přezkoumá většina. |
| 5 | Obchodní spory | Automatické podání u vývozního omezení vyžaduje platné opatření, doložené náklady na náhradu a oprávnění k jednání. Před podáním může opatření zaniknout. |
| 6 | Finanční krize | Bankovní kapitál, likvidita, problémové úvěry, zahraniční riziko, financování a dostupná devizová aktiva ovlivňují stres. K zahájení a k pokračování měnové krize slouží odlišné prahy. |
| 7 | Mír | Historický nejdřívější termín přezkumu války se ruší. Dosavadní průběh konfliktu, vyčerpání, cíle a přijetí podmínek jednotlivými stranami zůstávají součástí rozhodnutí. |
| 8 | Reforma ústavy | Podpora, schopnost financování a stav vlády se ověřují i při hlasování. Reforma monarchie potřebuje oprávnění, tlak na změnu a stabilitu. Krize může postup pozastavit. |
| 9 | Rozdělení moci | Kolektivní vláda, rotace předsednictví a referenda mají samostatná ustanovení. Rozsah decentralizace určují zákony a skutečná praxe. |
| 10 | Volby | Výchozí úprava v `openingLaws` a pozdější platný zákon určují pravidla volby. Pro novelu se ukládá i začátek účinnosti. Automatický návrh novely zatím upravuje volební práh. |
| 11 | Rodiny | Platné omezení a podpora rodin vstupují do porodnosti spolu s vymahatelností, náklady, vzděláním a věkovou strukturou. Změnu limitu musí schválit politický systém. |
| 12 | Veřejné finance | Rozpočtové pravidlo zahrnuje limit a cyklickou korekci. Při hlubokém propadu, bankovních problémech či politické krizi se může pozastavit. |
| 13 | Pomoc a dluhy | Dvoustranný program účtuje převod na obou stranách. Při restrukturalizaci se chrání stabilizační půjčky a nová emise. U pohledávek bez přiděleného věřitele se souhlas odvozuje souhrnně. |
| 14 | Obrana a základny | Smlouva určuje poskytovatele, příjemce a územní rozsah. Souhlas s umístěním sil má dobu platnosti, povolené složky, kapacitu a možnost odvolání. |
| 15 | Státnost | U výchozích sporných území se průběh jednání odvozuje od typu procesu, podpory, zastoupení, autonomie, ekonomických rozdílů a bezpečnosti. Identitu zde zastupuje typ uspořádání a přítomnost místní rady. |
| 16 | Technologie | Použitelná schopnost zahrnuje výzkum, výrobu nebo dovoz, výcvik a dostupnost výzbroje. U čipů se výchozí koncentrace mění investicemi a vstupem dalších výrobců. |
| 17 | Doktrína | Vhodnost postupu ovlivňuje dostupná technika, zkušenost, hrozba a doba přeškolení. Počáteční výcvik může vývoj ovlivňovat i po změně politiky. |
| 18 | Migrace | Nábor a návrat pracovníků vycházejí z potřeby práce, příjmů, ubytování, dostupnosti cest a podílu smluvních pracovníků. Budoucí migrační řada se neinterpoluje do běžné hry. |
| 19 | Měna | Mandát určuje možnost intervence a cílové pásmo. Rezervy omezují obranu kurzu. Pro měnovou integraci se sleduje délka plnění podmínek. |
| 20 | Kontrola změn | CI kontroluje změněné řádky zdrojů, JSON a CSV. Upozorňuje na kombinaci území, budoucího data a účinku. Jde o heuristiku, která nemusí zachytit závislost mezi různými soubory. |

### Hranice převodu

Převod se týká dvaceti uvedených oblastí. V projektu zůstávají konkrétní výchozí registry, například geografie územních sporů, průmyslová kapacita a existující politická uskupení. Některé další mechanismy stále používají kalendář, například historické přijímání členů WTO. To je samostatný mechanismus od podání nové obchodní stížnosti. Případná další migrace musí zachovat výchozí členství a rozlišit schválenou smlouvu od budoucího přijetí.

## Zopakování kontroly

Z kořene repozitáře po sestavení Release spusť v Bash následující příkazy. Každý běh používá denní krok celé hry s náhodnými událostmi a se všemi regiony. Výsledky do CSV vstupují až po kontrole běhů.

```bash
set -eo pipefail
out=$(mktemp -d)
for seed in 2000 42 2026
do
  dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll audit-all \
    data/scenarios/00-world.json 9497 "$seed" --calibration free | gzip > "$out/$seed.json.gz"
done
python3 scripts/world-autonomy-report.py --reports "$out"/*.json.gz --out "$out/report"
python3 scripts/test-world-autonomy.py
python3 scripts/world-autonomy.py --base HEAD
```

Porovnání vychází z místních referenčních řad a metodiky `world-validation.py`. Rok 2025 znamená poslední uzavřený rok k 1. lednu 2026. U obyvatel se porovnává střední stav za rok. Růst reálného produktu se vztahuje k základně roku 2000. Chybějící pozorování se nedoplňují nulou.

- [Roční bilance](annual.csv) obsahují součty celého světa. Sloupec `countries` udává počet zastoupených členů výchozího srovnávacího panelu.
- [Odchylky](errors.csv) obsahují počty dvojic, mediány absolutních a podepsaných odchylek i jednotky. Ukazatele nemají stejné pokrytí.
- [Země](countries.csv) uvádějí i největší odchylku podle měřítek projektu. [Pokrytí](coverage.csv) rozlišuje dostupnost simulované hodnoty a reference.
- [Odchylky po zemích](closing.csv) ukazují za poslední rok nejmenší, prostřední a největší podepsanou odchylku mezi běhy. Kladné hodnoty znamenají vyšší simulovanou hodnotu. Sloupec `seeds` uvádí počet dostupných porovnání.
- [Události](events.csv) uvádějí kumulativní počty a intervaly četností včetně obnovených konfliktů. [Kontrolní příznaky](flags.csv) shrnují neobvyklé rozdíly mezi regiony a vysoké obranné výdaje. Příznak sám o sobě nedokazuje chybu.
- [Četnosti](frequency.csv) používají orientační pásma projektu na 100 zemí za rok. Počet nově otevřených konfliktů nezahrnuje pokračování konfliktů z počátku hry.
- [Upozornění](warnings.csv) zachycují velké meziroční skoky a výslovně nahlášenou ztrátu všech regionů. Samotné chybějící pozorování země bez tohoto potvrzení kontrolou neprojde.
