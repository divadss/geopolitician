# Přenos hospodářských krizí ve World 2000

## Jak číst výsledky

Scénář začíná 1. ledna 2000. Volné běhy pracují se stejnou výchozí sadou 198 států a 3 470 regionů. Období do 31. prosince 2025 a zátěžový horizont do 31. prosince 2100 mají pro každé semeno společný počátek. První výsledek je přesným výřezem druhého. Kratší experimenty se od společného světa odchylují až po dvou měsíčních uzávěrkách. Výpočty běží po jednotlivých dnech přes `WorldEngine.Advance`. Žádný zásah CLI není v běžné hře naplánovaný.

Při kalibraci rozlišujeme tři období. Roky 2001–2012 slouží k ladění. Pro kontrolu přenositelnosti používáme roky 2013–2025. Starší verze simulace už mohly tyto roky využít. Od roku 2026 sledujeme stabilitu bez historického cíle. Výsledek pro rok 2100 není prognóza. V roce 2000 vzniká základna pro výpočet růstu a cen.

## Výsledky

Obě semena dokončila všech 1 212 měsíců a všech 28 krátkých pokusů prošlo porovnáním prvních dvou měsíců s kontrolou. Za celou dobu nehlásil panel nesoulad kontrolovaných bilancí. V tabulce uvádíme mediány jednotlivých zemí. Váha každé ekonomiky je stejná.

Oproti pokusu před úpravou obnovy produktivity klesl v roce 2050 medián dluhu ze 139,83 na 80,30 % HDP u semene 42 a ze 144,77 na 84,26 % u semene 2000. Počet států v poklesu se snížil ze 165 na 136 a ze 177 na 143. Jde o výsledek dvou alternativních světů. Dlouhodobá odchylka od skutečnosti pro tento rok zatím není měřitelná.

| Horizont | Semeno | Země | Růst (%) | Inflace (%) | Dluh (% HDP) | Země v poklesu | Nejdelší běžící pokles v letech |
|---|---:|---:|---:|---:|---:|---:|---:|
| 2001 | 42 | 198 | 3,24 | 3,13 | 52,64 | 31 | 1 |
| 2001 | 2000 | 198 | 3,11 | 3,19 | 52,77 | 39 | 1 |
| 2012 | 42 | 200 | 1,07 | 2,74 | 48,18 | 80 | 9 |
| 2012 | 2000 | 200 | 2,58 | 2,93 | 46,24 | 32 | 12 |
| 2025 | 42 | 202 | 3,13 | 3,04 | 63,03 | 52 | 14 |
| 2025 | 2000 | 204 | 1,88 | 3,56 | 60,88 | 63 | 9 |
| 2050 | 42 | 208 | -1,11 | 1,93 | 80,30 | 136 | 16 |
| 2050 | 2000 | 209 | -1,29 | 1,88 | 84,26 | 143 | 18 |
| 2100 | 42 | 212 | 0,83 | 1,90 | 82,27 | 83 | 10 |
| 2100 | 2000 | 215 | 0,33 | 1,84 | 86,84 | 91 | 5 |

### Dlouhodobá rizika

[Roční součty a země s největším zadlužením](stress.csv) počítají všechny úplné roky včetně základního roku 2000. Populace je průměr měsíčních hodnot v milionech, reálný produkt v bilionech výchozích USD a nominální vývoz v bilionech běžných USD. Počty zemí s finančními problémy zahrnují i pokračující epizody. V [ročním přehledu](annual.csv) se naproti tomu započítávají jen začátky epizod.

V roce 2100 má v obou světech 19 ekonomik dluh přes 200 % HDP. V prvním světě je 90. percentil 197,19 % a maximum 5 987,64 % ve Vanuatu. Ve druhém světě jsou tyto hodnoty 185,70 % a 1 043,55 % ve Svatém Kryštofu a Nevisu. V prvním běhu u Vanuatu klesl mezi roky 2050 a 2090 součet nominální jistiny ve splatnostních koších o 7 %, zatímco reálný roční produkt se snížil o 84 %. V roce 2090 byla země v prodlení již 668 měsíců. Velká část jistiny je v domácí měně. Odpis způsobilé zahraniční jistiny tento problém sám nevyřeší. Věrohodnost délky těchto krizí i obnovy po propadu zůstává omezená. Žádnému státu jsme dluh ani výstup ručně neupravovali.

### Odchylky od historických řad

| Rok | Semeno | Růst (p. b.) | Inflace (p. b.) | Rezervy (%) | Dovoz (%) | Vývoz (%) | Odchylka krytí dovozu (měsíce) | Zemí s krytím |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| 2001 | 42 | 2,31 | 1,48 | 23,54 | 9,56 | 9,47 | 0,02 | 140 |
| 2001 | 2000 | 2,57 | 1,49 | 22,81 | 9,46 | 9,35 | 0,02 | 140 |
| 2012 | 42 | 3,83 | 1,50 | 58,45 | 27,68 | 34,55 | -1,09 | 145 |
| 2012 | 2000 | 2,34 | 1,47 | 59,47 | 27,50 | 34,35 | -1,23 | 146 |
| 2025 | 42 | 3,00 | 1,70 | 66,05 | 36,49 | 46,15 | -0,84 | 93 |
| 2025 | 2000 | 2,47 | 1,82 | 64,12 | 32,88 | 44,91 | -0,97 | 94 |

Medián absolutní chyby rezerv v roce 2025 přesahuje 60 %. Nižší hodnota obchodu vysvětluje část rozdílu. Pro stejné země a roky proto porovnáváme i koncové rezervy dělené průměrným měsíčním dovozem. Sloupce `coverBiasMonths` a `coverAbsoluteMonths` obsahují medián podepsané a absolutní odchylky. U zemí s výchozím produktem do 1 000 USD na osobu chybí proti historii zhruba 1,6–1,8 měsíce krytí, u nejvyšší skupiny zhruba 0,4–0,5 měsíce. V roce 2025 chybí srovnatelné reference dluhu. Historická přesnost v delším období zůstává omezená.

### Krátké pokusy

Zásahy začínají v březnu po dvou shodných uzávěrkách. Opakované omezení se naposledy nastavuje v srpnu. Tabulka ukazuje rozdíl reálného produktu za daný měsíc proti stejnému světu bez zásahu, v procentech. Sloupce uvádějí hodnoty pro semena 42 a 2000. Rozsah vstupů je určen pro zátěžové testování. Pokusy nereprodukují konkrétní historická období.

| Pokus | Zásah | Srpen 42 | Srpen 2000 | Prosinec 42 | Prosinec 2000 |
|---|---|---:|---:|---:|---:|
| Argentina (`ARG`) | Omezení přístupu k dluhopisům a výpadek zahraničních nabídek | -21,65 | -21,82 | -18,75 | -18,25 |
| Zimbabwe (`ZWE`) | Cenový a měnový šok, propad důvěry | -18,51 | -21,55 | -0,99 | -10,10 |
| Japonsko (`JPN`) | Poptávkový faktor 0,85 | -7,45 | -7,19 | -0,69 | -0,65 |
| Řecko (`GRC`) | Přijetí společné měny a omezení financování | -11,50 | -11,51 | -9,92 | -10,03 |
| USA (`USA`) | Hypoteční sazba 16 %, výběry a vyšší riziková přirážka | 0,14 | 0,16 | -2,89 | -2,36 |
| Čína (`CHN`) | Úvěrová expanze a spekulace | 0,27 | 0,27 | 0,82 | 0,80 |
| Venezuela (`VEN`) | Pokles faktoru běžných vývozních zakázek na 0,15 | -0,01 | -0,01 | 0,07 | -0,01 |
| Nigérie (`NGA`) | Zmrazení 97 % rezerv | -3,44 | -3,86 | -2,99 | -2,94 |
| Německo (`DEU`) | Výrobní faktor 0,72 a faktor objednávek 0,65 | -26,18 | -26,15 | -1,51 | -1,50 |
| Svět (`world`) | Jednorázové zahájení světového konfliktu | -4,44 | -6,26 | -7,72 | -8,02 |
| Navíc · Česko (`tax`) | Hráčský příkaz za 8 000 kreditů, daň z příjmů vyšší o 8 p. b. | -0,44 | -0,44 | -0,44 | -0,46 |
| Navíc · Argentina (`roll`) | Stejný výpadek trhu se splatností krátké jistiny během čtvrtletí | -21,67 | -21,84 | -18,76 | -18,25 |
| Navíc · Venezuela (`wells`) | Jednorázová ztráta 65 % těžební kapacity ropy | -20,48 | -20,61 | -30,94 | -27,77 |
| Navíc · Čína (`property`) | Tři měsíce expanze, pak tři měsíce omezeného financování | -10,46 | -10,25 | -13,55 | -13,21 |

- V srpnu klesl český produkt po německém výpadku v obou světech o 0,34 %. Při světovém konfliktu byl prosincový světový dovoz v USD nižší o 15,81 a 15,82 %.
- Zásah do běžných objednávek sotva pohnul venezuelským produktem. Samostatný výpadek těžby přímo omezil dodávky ropy. Oba pokusy jsou v tabulce, aby se účinky nezaměňovaly.
- Samotné spekulace v Číně zvedly prosincový index bydlení oproti kontrole o necelé procento. Následný útlum financování snížil výrobu výrazněji než ceny bydlení. Ani tento test neprokázal výrazný pád cen nemovitostí.
- V dlouhém běhu nastal v roce 2032 případ, kdy regionální mzdy pokrývaly i pracovníky, kteří na konci měsíce už nebyli rezidenty. Při vyšším počtu pracovních sil než rezidentů nyní rozdělení mezi občany a cizince zachovává míru nezaměstnanosti a respektuje koncový počet obyvatel. Mzdy za již vykonanou práci se nemění. Obě semena jsme po opravě spustili znovu od ledna 2000. Před další úpravou produktivity jsme potvrdili shodu obou historických řad s výsledky před opravou.

- Ve druhém běhu nastal v roce 2035 pád při volbách do komory bez výchozího volebního zákona. Při chybějícím zákonu se rozhodnutí o sestavení vlády nyní řídí platnou ústavou. Oba světy jsme opět spustili od začátku.
- Při další kalibraci se ukázalo, že dlouhodobě slabá důvěra každý rok znovu snižovala produktivitu ze stejné příčiny. Model nyní vede dříve dosaženou produktivitu, která při nepoužívání pomalu klesá. Po úvodní fázi se část ztráty může obnovit skutečně dokončenými investicemi. Rychlost omezuje dostupná práce, elektřina, vstupy, vzdělání a úvěrové podmínky. Neexistuje zaručená spodní hranice HDP ani předepsaný rok zotavení.
- Po spuštění posledních dvou dlouhých běhů jsme při rozšíření testů ještě upravili případ, kdy domácnost neplatí žádné základní účty. Bez těchto účtů se jí už neuvolní mimořádná část rezervy na jejich úhradu. Tuto poslední změnu jsme ověřili opakováním prvních 24 měsíců obou světů a všech krátkých pokusů. Pro období od roku 2002 jsme celý běh s touto dílčí opravou neopakovali.

## Co ověřuje každá část modelu

Čísla odpovídají původnímu seznamu. Některé stavební prvky už byly v simulaci před touto změnou, zejména splatnostní koše, skupiny bank a domácností, evidence ložisek a obchodní faktury.

| Body | Mechanismus a kontrola |
|---|---|
| 86–87 | Výchozí reálný produkt na osobu dělí země do skupin pod 1 000, od 1 000 do 10 000 a od 10 000 USD. Krizový průřez zahrnuje bankovní, měnovou nebo dluhovou krizi, inflaci alespoň 20 % či pokles přes 5 %. Skupiny se překrývají. |
| 88–90 | Vedle mediánu chyby sledujeme 90. percentil. Délka poklesu je počet souvislých let záporného růstu. Počítáme začátky souvislých let se stresem bank nebo měny od 0,5 a s prodlením státu alespoň tři měsíce či odpisem dluhu. Události uvnitř jednoho roku se počítají jen jednou. |
| 91–95 | Korelace růstu s inflací a dluhem, párový zásah přes hráčský příkaz, rozdělení období a vývoj rozptylu. U skupin alespoň deseti zemí upozorní pokles poměru 90. a 10. percentilu produktu na osobu pod 60 % původní hodnoty. Další příznaky sledují nezvykle podobný růst, vysoký medián dluhu či inflace. |
| 1–4 | `EconomicLinksModel.Update` odděluje očekávaný vývoj cen, reakci mezd a rychlost utrácení. Vliv nákupů dluhu závisí na skutečných nákupech v rozvaze a nezávislosti banky. Měsíční mzdové a cenové změny vstupují do nákladů dalšího období. |
| 5–8 | Nedůvěra zvyšuje podíl soukromých úspor v cizí měně. Záporná očekávání odkládají nákupy, nevyužité kapacity tlumí ceny. Důvěra se obnovuje postupně. První pozorování nestačí k určení trendu. |
| 9–12 | `EconomicFinance.External` rozlišuje rezervy, zastavené a zmrazené prostředky, přímé investice a soukromé úspory. Odliv kapitálu reaguje na ztrátu podpory vlády, důvěry i úvěrového přístupu. |
| 13–16 | Obrana parity při nedostatku deviz stojí více likvidity. Platby za dovoz mají přednost před dobrovolnými nákupy rezerv. Poptávka po dodatečném dovozu reaguje na volné prostředky po předchozích objednávkách. Platební bilance zachovává protizápis. |
| 17–21 | Ověřujeme kladný výstup a nezáporný výchozí dluh každého státu a součet tří splatnostních košů. Rozdíl dlouhé a krátké sazby ovlivňuje nové emise. Nové měnové složení vychází z poptávky věřitelů a dostupnosti deviz. Staré závazky se přeceňují při změně kurzu. Zahraniční jistina zůstává souhrnným účtem v USD. |
| 22–25 | `FinancialCrises.Relieve` počítá souhlas věřitelského fondu, způsobilou jistinu a částečný odpis. Po dohodě se přístup k financování obnovuje postupně. Bankovní riziko zahrnuje expozici vůči státu. Jednotliví věřitelé nejsou samostatní agenti. |
| 36–40 | Retailové, podnikové a mezinárodní banky sdílejí vyrovnanou síť pohledávek. Nákaza přichází přes obchodní a vlastnické vztahy. Minulé uvolnění standardů a současný stres ovlivňují dostupný úvěr. |
| 41–45 | Nucené prodeje snižují hodnotu zástav. Nedůvěra a pojištěný podíl vkladů ovlivňují výběry. Nekrytý pojištěný výběr může vést k rekapitalizaci v mezích hotovosti a dluhového financování. Jde o veřejnou záruku, bez samostatného pojišťovacího fondu. Úvěrový útlum přetrvává po opravě bilance. |
| 46–50 | Regionální ceny reagují na poptávku, volné byty, zaměstnanost a financování. Pohyblivá část sazby se mění ihned, u fixovaných úvěrů se za měsíc obnovuje jedna šedesátina. Splátky domácností vstupují do zatížení a rizika nesplácení. |
| 51–55 | Tržní korekce a nucené prodeje působí na ceny. Zpožděné projekty vstupují do dokončeného bytového fondu až po obnově financování. Vysoké náklady bydlení omezují porodnost i pracovní migraci. |
| 66–70 | Poptávka partnerů, souběžné škrty a stav skladů ovlivňují objednávky. Podniky přizpůsobují investice a obsazená pracovní místa postupně. |
| 71–75 | Dlouhodobá nezaměstnanost omezuje kvalifikaci, zvýšené sazby i bankovní stres doznívají. Růst nákladů dovozu se může sejít s propadem poptávky. Stagflace vychází z těchto společných podmínek. |
| 56–60 | Pět příjmových skupin vede odděleně příjmy, hotovost, cenné papíry, bydlení a dluh. Nové úvěry mění rozložení závazků pomalu. Vlastní koš, náklady obsluhy dluhu a důvěra ovlivňují odklad spotřeby. |
| 61–65 | Při ztrátě práce se základní výdaje částečně financují z úspor. Přechody mezi skupinami a dědictví přerozdělují existující úspory. Výsledná životní úroveň kombinuje služby, příjem, bydlení a finanční napětí. |
| 26–30 | Malé, střední a velké podniky mají odlišnou efektivitu. Ztráty urychlují zániky, koncentrace omezuje vstup konkurence a ovlivňuje cenovou přirážku. Počty zahrnují akvizice a necelé toky se převádějí dál. |
| 31–35 | Mzdové náklady, přístup na trh a výnosy řídí umístění kapitálu. Obnova zaniklých kapacit závisí na opotřebení, zkušenostech a investicích. Podíly odvětví využívají průzkumy a vlastní historii. Specializované regiony těží z přístupu k dopravě a sítě firem. |
| 76–80 | Délka vztahu a spolehlivost ovlivňují obnovu kontraktu a náklad na zaučení dodavatele. Certifikace je vyjádřena přechodnou nákladovou přirážkou. Nedostatek vstupů a náklady náhrady se přenášejí přes výrobní síť. Faktury rozlišují původ, prodejce a přesměrování. |
| 81–85 | Zisk zahraničních investorů je omezen realizovaným ziskem a jejich kapitálem. Reinvestovaná část má párový zápis v důchodech a přímých investicích. Výpadek dominantního odběratele působí silněji než stejný výpadek malého trhu. Rozpad vztahu zvyšuje náklady nahrazování dodávek. |

## Opakování měření

Z kořene repozitáře s .NET 11 a Pythonem 3.11 nebo novějším. Každý proces založí samostatný plný svět. Položka `free` pokrývá první dva horizonty. Každé semeno má dalších deset základních pokusů a čtyři doplňkové. Celkem je to 30 běhů. Výpis postupu jde na standardní chybový výstup.

```bash
set -euo pipefail
export DOTNET_PROCESSOR_COUNT=2 DOTNET_GCConserveMemory=1 DOTNET_gcServer=0
dotnet build src/WorldSim.Cli -c Release
cli=src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll
world=data/scenarios/00-world.json
out=$(mktemp -d)
for seed in 42 2000; do
  for mode in free ARG ZWE JPN GRC USA CHN VEN NGA DEU world tax roll wells property; do
    months=12
    if [ "$mode" = free ]; then months=1212; fi
    dotnet "$cli" economic-panel "$world" "$mode" "$seed" "$months" | gzip -1 > "$out/$seed-$mode.gz"
  done
done
python3 scripts/economic-panel.py "$out"
```

[Roční přehled](annual.csv) obsahuje údaje pro všechny státy, tři výchozí příjmové skupiny a krizový průřez. Zařazují se jen souvislé úplné roky. `growth`, `inflation` a `debt` jsou mediány v procentech. Sloupce s koncovkou `N` uvádějí počet dostupných historických srovnání, `Median` a `P90` medián a 90. percentil absolutní odchylky. Růst reálného produktu a průměrných ročních cen i podíl dluhu porovnáváme v procentních bodech, koncové rezervy a roční obchod relativně v procentech. Změny hranic mohou ovlivnit meziroční srovnání. Prázdné pole znamená chybějící srovnání. Po roce 2025 se odchylky nepočítají.

[Měsíční zásahy](effects.csv) uvádějí sledovanou veličinu ve světě bez zásahu a se zásahem. Sloupce `outputPct`, `worldOutputPct`, `tradePct` a `czechOutputPct` jsou procentní rozdíly měsíčního reálného produktu dané země, světového produktu, světového nominálního dovozu v USD a českého produktu oproti souběžné kontrole. `wars` je počet zemí zapojených do konfliktů. Sloupce končící na `Delta` jsou prosté rozdíly v původních jednotkách, např. 0,01 u podílu dluhu znamená jeden procentní bod. U světového konfliktu zůstávají národní rozdíly prázdné.

### Srovnání se stavem před úpravou

[Stejné země a reference za roky 2000 a 2001](paired-opening.csv) porovnávají 8 302 dvojic pozorování s verzí `bfb70581`. Pro obě verze spusť pro každé semeno `dotnet "$cli" audit-all "$world" 731 "$seed" --calibration free` a ulož výstup pomocí gzip do složek before a after. Použij `python3 scripts/compare-economic-autonomy.py --before before/*.json.gz --after after/*.json.gz`. Bezrozměrné skóre používá 65 % mediánu absolutní chyby, 25 % jejího 90. percentilu a 10 % absolutní hodnoty mediánu podepsané chyby. Po vydělení stupnicí ukazatele se průměruje přes semena. Nižší skóre je lepší. Tato kontrola používá vlastní agregaci inflace z měsíčních meziročních temp.

V roce 2001 kleslo skóre chyby inflace z 0,880 na 0,793, dovozu z 0,569 na 0,532, rezerv z 0,953 na 0,928 a dluhu z 0,768 na 0,756. Kontrola tříprocentní tolerance označila zhoršení vývozu a kurzu v roce 2000 a vývozu, růstu a příjmu v roce 2001. U příjmu jsou k dispozici jen údaje 38 zemí na semeno. Výsledky nelze přenášet na celou dobu běhu.

V průběhu ladění jsme omezili reakci očekávání na jedinou uzávěrku, přenos počáteční extrémní inflace a nákup rezerv při malém krytí dovozu. U hypoték se do nucených prodejů promítá jen odpovídající část úvěrového rizika. Kontroly sledují také rozklad rezerv, párování mezibankovních pohledávek a dluhů a světový součet vývozu a dovozu.
