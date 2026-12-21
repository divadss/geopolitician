# Mezinárodní krize ve World 2000

Od první měsíční uzávěrky se vyhodnocují podmínky ve světě, výsledky se ukládají do historie a dopady vstupují do navazujících rozhodnutí a účtů. Hra nepoužívá seznam událostí s předepsanými daty. Uložená hra bez mezinárodního přehledu získá první stav při další uzávěrce. U starší hry tím nelze zpětně rekonstruovat vývoj kapacit před načtením.

## Rozsah

| Oblast | Co simuluje hra | Omezení |
|---|---|---|
| 1. Převraty | Převrat u souseda dočasně zvyšuje riziko v méně odolných režimech. Protestní vlny mohou přenášet také diaspory. | Bez stálé armády nelze zahájit vojenský převrat. |
| 2. Nadnárodní organizace | Místní ozbrojené skupiny mohou proniknout přes pozemní hranici, sdílet síť a vyvolat mezinárodní incident. | Pravděpodobnost šíření závisí na kontrole a slabosti souseda. |
| 3. Rozpad státu | Několik frakcí soutěží o různé regiony, hrozí přeběhnutí vojáků a zahraniční uznání. | Proklamace sama nepřepisuje právní hranice. |
| 4. Finanční sankce | Zmrazení části deviz, ztráta platebních kanálů, riziko u obchodních partnerů a postupné přesměrování obchodu. | Zmrazená aktiva zůstávají ve vykazovaném stavu rezerv, nelze je utratit. |
| 5. Pandemie | Z domácí zdravotní krize může vzniknout světový šok. Cestování, zdravotnictví a důvěra ovlivní omezení, výkon a výdaje. | Souhrnný sociální a ekonomický model. |
| 6. Polovodiče | Mění se rozložení kapacit, dostupnost vstupů a náročnost průmyslu na čipy. | Samostatné továrny a výrobní procesy se nesledují. |
| 7. Výpadky | Narušení digitálních služeb, infrastruktury a spojení s dopadem na důvěru a výrobu. | Připsání odpovědnosti je samostatné a může zůstat neznámé. |
| 8. Zahraniční vliv | Politická orientace, volby, odhalené zasahování a závislost na věřiteli ovlivňují politiku. | Vliv nemění přímo počet mandátů. |
| 9. Zahraniční posádky | Vnitřní konflikt může po ztrátě vnější ochrany zesílit. | Záleží na velikosti podpory vzhledem k domácím silám. |
| 10. Bezpečnost dopravy | Ohrožení osmi námořních průchodů omezuje kapacitu a zvyšuje pojistné. | Pojistné je oddělené od poplatku provozovateli průplavu. |
| 11. Zahraniční mise | Doprovod lodí, zásah proti ozbrojené síti a mírová mise s mandátem. | Počty vycházejí z aktivních sil, výdaje z volných prostředků a omezené části již uhrazených armádních nákladů. |
| 12. Diplomacie | Odvolání velvyslance, přerušení styků, rozhovory a normalizace po uklidnění situace. | Obnova po přerušení vyžaduje alespoň rok klidu. |
| 13. Migrace | Tlak na integraci, politická odezva, dohody sousedů a využití migrace ve sporu. | Význam má poměr příchozích k velikosti cílové země. |
| 14. Voda | Plnění nádrží, napětí a dohody mění dostupnost vody a zemědělskou produkci po proudu. | Pilot zahrnuje Modrý Nil, Eufrat, Tigris a Indus. |
| 15. Bloky | Kolem velmoci může vzniknout skupina zemí s částí plateb v místních měnách. Členství reaguje na vztahy a války. | Blok nezavádí společnou měnu ani automatickou vojenskou alianci. |

## Ověřené vstupy a odhady

[The 2001 CIA World Factbook](https://www.gutenberg.org/ebooks/27638) slouží jako nejbližší ověřený popis pro otevření v lednu 2000. U AND, COK, DMA, FSM, GRD, KIR, LCA, LIE, MHL, NIU, NRU, PLW, SLB, TUV, VCT, VUT a WSM nezapočítáváme policii, polovojenské složky ani záruky jiných zemí jako vlastní pravidelnou armádu. Nastavení je v [úvodním katalogu](../../data/catalogs/opening-calibration-2000.json).

[SIA a BCG, 2020, graf 2](https://www.semiconductors.org/wp-content/uploads/2020/09/Government-Incentives-and-US-Competitiveness-in-Semiconductor-Manufacturing-Sep-2020.pdf) udávají podíly instalovaných kapacit v osmipalcových ekvivalentech. Graf vynechává malé provozy a menší průměry. V roce 2000 vychází USA 19 %, Evropa 24 %, Japonsko 17 %, Jižní Korea 13 %, Tchaj-wan 22 % a ostatní 3 %. Pro pevninskou Čínu zbývají po zaokrouhlení 2 %. Rozdělení Evropy a ostatních mezi jednotlivé státy je modelové.

Váhy expanze patnácti výrobních center, doba náběhu investic, měsíční obnova 0,9 % kapacity a ukazatel technické vyspělosti jsou odhady. Vstupují investice, vybavení elektronického průmyslu, vzdělání, dodávky součástek a finanční omezení. Podíl pokročilé výroby na poptávce roste s přijetím digitálních technologií. Při výpadku nad 5 % mohou firmy objednat dodatečné součástky až do čtvrtiny původní hodnoty objednaných komponent. Zásoby snižují potřebu náhradních dodávek. I dodatečné objednávky procházejí finančními a obchodními omezeními. [SIA a BCG, 2021, str. 47](https://www.semiconductors.org/wp-content/uploads/2021/05/BCG-x-SIA-Strengthening-the-Global-Semiconductor-Value-Chain-April-2021_1.pdf) rozlišují pokročilou logiku a celkovou kapacitu. Koncentrace konkrétního výrobního procesu není použitelná jako podíl na všech čipech. Hodnoty z roku 2020 neslouží jako povinný cílový stav hry.

## Kalibrace

Používáme [společnou metodiku](world-optimizer.md) a dvě počáteční hodnoty generátoru, 2000 a 42. Výchozí běhy zahrnují [předchozí úpravu energetické účinnosti](world-growth-energy.md). Výsledky let 2000–2017 slouží k porovnání parametrů. Roky 2018–2025 vykazujeme samostatně. Jde o zpětné srovnání, protože při vývoji už byly známé výsledky předchozích verzí za celé období. Nižší skóre představuje menší chybu na 31 metrikách s přímým srovnáním.

### Převraty v letech 2000–2017

Podle řady Powell a Thyne eviduje historický panel 22 úspěšných a 28 neúspěšných převratů. V tabulce je první číslo počet úspěšných převratů a druhé počet neúspěšných pokusů. Porovnáváme vždy dvě varianty stejné meziverze.

| Mezikrok | Násobek rizika | Základ úspěchu | Seed 2000 | Seed 42 | Skóre |
|---|---:|---:|---:|---:|---:|
| Armády a přenos politických krizí | 1 | 0,435 | 22 / 21 | 31 / 20 | 0,969348 |
| Vyšší riziko | 1,28 | 0,410 | 26 / 24 | 43 / 24 | 0,973570 |
| První společný běh krizí | 1 | 0,435 | 21 / 23 | 32 / 22 | 0,973766 |
| Nižší úspěšnost | 1 | 0,375 | 21 / 23 | 31 / 23 | 0,974182 |

Zůstává násobek 1 a základ 0,435. Zvyšování rizika vedlo zejména u druhého seedu k příliš mnoha úspěšným převratům. Návratnost dalšího ladění na dvou průchodech je omezená. Parametry šíření ozbrojených skupin a výskytu globální zdravotní krize jsou přístupné jako `BranchRisk` a `PandemicRisk`. Výchozí hodnoty 0,055 a 0,0035 jsou měsíční koeficienty před zohledněním nutných podmínek.

### Prvních pět let

U čistých vývozců ropy s rychlým předchozím růstem, vysokými přímými zahraničními investicemi a bez samostatného plánu těžby zůstává malá část růstu v úvodním cyklu. Tato úprava nepřidává trvalý růst. V Angole je kumulovaný růst při poslední kontrole 25,32 % proti 36,58 % ve srovnávací řadě. Rozdíl 11,25 procentního bodu zůstává výrazný, i když vyhovuje původní mezi 11,49 bodu.

| Citlivost vývozní kapacity na kvalitu | Medián absolutní chyby vývozu 2003 | Výsledek podle původního limitu 14,6915 % |
|---|---:|---|
| 0,10 | 15,1028 % | Nad limitem |
| 0,12 | 15,3408 % | Nad limitem |
| 0,14 | 14,6186 % | V limitu |

Pro všechny ekonomiky platí stejná citlivost 0,14. V roce 2003 má srovnatelný údaj o vývozu 159 zemí. Pětiletá kontrola celého světa s výchozím nastavením prošla včetně rozkladů účetnictví. Referenční soubory ani meze se neměnily.

### Reprodukce

Z kořene repozitáře po sestavení CLI v konfiguraci Release lze oba průchody a jejich kontrolu spustit takto.

```bash
for seed in 2000 42; do
    python scripts/world-validation.py --years 26 --seed "$seed" --out ".local/crises-review/$seed"
done
python scripts/world-validation.py --report .local/crises-review/2000/audit.json \
    --out .local/crises-review/2000 --baseline docs/calibration/world-results-2025.csv
```

Hodnoty ve sloupci `annual` souboru `rare-events.csv` se sčítají v příslušném období. Počítají se zprávy o začátku jednotlivých epizod. Například připojení dvou států ke stejné misi znamená dvě účasti a omezení cestování v deseti zemích deset národních reakcí. U výroby čipů se čte ukazatel `chipCapacity` v ročním uzávěrkovém záznamu země. Lednová uzávěrka se vztahuje k předchozímu roku.

## Výsledky 2000–2025

Oba světy začaly se 198 zeměmi. Po 9 497 dnech obsahovaly 204 a 205 zemí. Ve všech 52 ročních kontrolách prošly účetní identity. [Přehled četností](world-crises-events.csv) rozlišuje období, oba průchody i dostupné historické součty. Prázdné pole znamená chybějící historické srovnání.

| Událost | Seed 2000 | Seed 42 | Historický součet |
|---|---:|---:|---:|
| Úspěšný převrat | 28 | 40 | 36 |
| Neúspěšný pokus | 33 | 25 | 36 |
| Přerušení diplomatických styků | 16 | 21 |  |
| Obnovení styků | 16 | 20 |  |
| Zmrazení rezerv | 0 | 2 |  |
| Globální zdravotní krize | 0 | 1 |  |
| Účast v protiteroristické koalici | 72 | 130 |  |
| Účast na mírové misi | 15 | 20 |  |
| Účast na ochraně plavby | 3 | 4 |  |
| Významný nedostatek čipů v konkrétní zemi | 59 | 87 |  |

Oba průchody podhodnotily neúspěšné pokusy o převrat. Ani jednou se neobjevilo vyhlášení přeshraničního samozvaného státu, velké stažení posádky při vnitřním konfliktu, odhalení hybridní kampaně ani nová dohoda o vodě po předchozí neshodě. U těchto výsledků nelze ze dvou průchodů odvodit skutečnou pravděpodobnost. Vynucený test například ověřuje vyhlášení společného útvaru frakcemi ve dvou zemích a náklady reakce. Takový test neříká, jak často situace nastane sama.

### Dovoz při výpadcích

Po prvním dlouhém běhu vyšla u dovozu roku 2020 mediánová absolutní chyba 44,04 % oproti hranici 43,89 %. Samotné zvýšení objednávek náhradních dílů společně s novými vahami kapacit vedlo k chybě 44,40 %. Při konečném zúčtování se už neúčtuje nedostupná část původní dodávky. Alternativní objednávky pokrývají před zohledněním zásob nejvýše polovinu výpadku nad 5 %. Ve výrobě se ze stejného důvodu nepřičítá znovu nedostatek zohledněný ve fakturovaných dodávkách. Výsledná chyba je 41,75 % pro seed 2000 a 40,41 % pro seed 42. Vývojáři při této opravě vycházeli také z výsledků roku 2020, takže období 2018–2025 nepředstavuje nezávislý test.

### Rozložení výrobních kapacit čipů

[Podíly po zemích](world-crises-chips.csv) se v každé roční uzávěrce před zaokrouhlením sčítají na 100 %. Srovnání pro rok 2020 používá hodnoty 2020E z grafu 2 studie SIA a BCG. Jde o dobové odhady zaokrouhlené na celá procenta. Rok 2025 ukazuje průběh hry.

| Oblast | Start 2000 | SIA 2020E | Hra 2020, seed 2000 | Hra 2020, seed 42 | Hra 2025, seed 2000 | Hra 2025, seed 42 |
|---|---:|---:|---:|---:|---:|---:|
| USA | 19 % | 12 % | 12,55 % | 12,60 % | 12,73 % | 12,79 % |
| Evropa | 24 % | 9 % | 9,56 % | 9,36 % | 8,84 % | 8,75 % |
| Japonsko | 17 % | 15 % | 15,22 % | 14,50 % | 15,06 % | 13,98 % |
| Jižní Korea | 13 % | 21 % | 21,21 % | 21,68 % | 21,49 % | 21,89 % |
| Tchaj-wan | 22 % | 22 % | 22,38 % | 22,45 % | 22,33 % | 22,87 % |
| Pevninská Čína | 2 % | 15 % | 14,11 % | 14,47 % | 14,58 % | 14,80 % |

V prvním společném průchodu mělo Japonsko v roce 2020 pouze 12,25–12,62 % světové kapacity. Po zvýšení jeho váhy v nových projektech z 13 na 16 při zachování součtu vah vychází 14,50–15,22 %. U všech šesti uvedených oblastí je odchylka do jednoho procentního bodu. Počáteční rozdělení i investiční koeficienty ovlivňují výsledky, takže nejde o nezávislou předpověď.

### Srovnání s verzí před přidáním krizí

Historická validace s původními limity prošla na výchozím seedu pro prvních pět let i pro všech 26 let. [Párové srovnání na obou seedech](world-crises-objectives.csv) ukazuje mírný nárůst souhrnné chyby. Přísnější kontrola optimalizátoru s tolerancí 3 % u jednotlivých metrik neprošla.

| Období | Původní skóre | Nové skóre | Změna chyby | Metriky nad tolerancí |
|---|---:|---:|---:|---|
| 2000–2017 | 0,970395 | 0,975156 | +0,49 % | převraty, populace |
| 2018–2025 | 1,846890 | 1,860306 | +0,73 % | převraty, neúspěšné pokusy, délka života, populace |

Jde o změnu normalizovaného skóre, nikoliv o procentní odchylku počtu obyvatel. V roce 2025 má výchozí běh 8,312 miliardy obyvatel a medián absolutní chyby populace napříč 193 porovnatelnými zeměmi je 5,60 %. Přesnost četnosti převratů je třeba ověřit na více průchodech. Srovnání po letech penalizuje i převraty, které proběhnou v jiném roce než ve skutečnosti.
