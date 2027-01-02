# Ekonomická pravidla ve volné simulaci

## Co určuje chování země

1. **Budoucí události.** Průzkum spokojenosti JGSS a potravinová pomoc schválená až po startu patří do referenčního běhu. Ve volné hře se potřeba dovozu vybavení mění s postupem výstavby. Krizová pomoc reaguje na žádost, schodek, přebytek dárce a volnou dopravní kapacitu.
2. **Kurz a měnová krize.** Dostupnost deviz po cenovém šoku závisí na růstu cen, paralelní prémii a důvěře. Obnovení důvěry umožní návrat k běžným platbám. Měnová unie a ztráta samostatné politiky omezují vlastní nákupy dluhopisů.
3. **Stagnace.** Ztrátové úvěry, nízká inflace a věková struktura zpřístupňují model rozvah. Tempo ozdravování závisí na kvalitě úvěrů a kapitálu bank. Dopad na kurz vzniká při skutečném snižování zadlužení nebo nákupech centrální banky.
4. **Regionální rozpočty.** O vlastních příjmech, rodinné pomoci a úvěrech rozhodují pravomoci samosprávy. Při ztrátě pravomocí se zastaví nové zadlužování a staré závazky se dál splácejí. Přerozdělení uvnitř země zachovává společný rozpočet.
5. **Zásobování.** Dostupnost a kvalita silnic, železnice, splavnost a přetížení omezují kapacitu tras. Hustota obyvatel a urbanizace vstupují do prostoru pro růst zemědělství a místních zásob.
6. **Těžba.** Měsíční těžební kapacita v tunách a náklad na tunu určují podíl na ekonomice. U konečných ložisek zůstává v základu i kapacita ztracená vyčerpáním. Vývozní marže se počítá pouze z prodané domácí těžby. Nedostatek elektřiny mění skladbu pracovních míst po první uzávěrce.
7. **Zdravotní péče.** Podíl pojištěných se mění postupně podle prostředků, personálu, dostupnosti a politiky. Úhrada výkonů a dostupná kapacita zůstávají samostatnými omezeními.
8. **Finanční centra.** Příjmy ze správy aktiv závisejí na velikosti bank vůči ročnímu produktu, struktuře aktiv a financování a otevřenosti trhu. Ztráta solventnosti odstraní výhodu. Jistina klientů se do produktu nezapočítává.
9. **Obchod a práce.** Dojíždění vychází z místních mezd, nabídky práce, přístupnosti hranic a dopravy. Pobytová registrace se řídí pravidly pohybu a samostatnými pobytovými režimy. Zrušení počátečního obchodního omezení vydávající vládou se eviduje s datem účinnosti. Pozdější sankce a válečné uzávěry se vyhodnocují samostatně.
10. **Kontrola změn.** Kontrola CI odmítá nové přímé podmínky s identifikátorem země nebo regionu ve výpočetním kódu. Další podezřelé vazby na budoucí letopočet hlásí k revizi. Jde o kontrolu změněných řádků, která neodhalí každý nepřímý odkaz.

## Vstupy k začátku hry

Katalogy přebírají hodnoty používané v původní verzi `83852a0c`. Nové koeficienty odezvy jsou parametry modelu. Nejde o novou historickou rešerši.

- `financial-opening-2000.json` obsahuje zlomky pojištěných, podíly držitelů dluhu, výchozí podíly veřejných aktiv na HDP, neobsazenost, roční inflační očekávání a počáteční stav stagnace a oddlužování. Chybějící údaje mají společný postup odvození.
- `local-boards-2000.json` uchovává místní měnu, jednotky za dolar a oddělený pobytový režim Hongkongu a Macaa. Kurzový údaj sám o sobě neurčuje registraci.
- `commuter-links-2000.json` obsahuje geografické spojnice, relativní dostupnost trajektů a u již rozestavěného pevného spojení přes Øresund i termín zprovoznění a náběh v měsících. Pohyb dále omezují hranice, válka, stav infrastruktury a pracovní místa.
- `trade-restrictions-2000.json` zachovává počáteční omezení USA vůči Íránu podle EO 12957, 12959 a 13059. Koeficienty představují průchodný díl obchodů v jednotlivých odvětvích. Datum zrušení se ukládá ve stavu hry.
- [Historický program WFP](../potravinova-energie.md#japonská-pomoc-kldr-přes-wfp) byl schválen až v březnu 2000. Test historického scénáře ověřuje účtování zásilky při řízeném nedostatku.

## Kalibrace a kontrola

Pro každý výpočet používám kompletní scénář World 2000, režim `free`, 731 dní od 1. ledna 2000 a stejná dvě semena. Panel zahrnuje 198 zemí a 3 470 regionů. V původní verzi neprošla dvakrát kontrola stabilizačního fondu Chile u semene 2000 a jednou Singapuru u semene 42. Výchozí hodnoty proto slouží pouze k porovnání. Upravené běhy musí projít celou kontrolou.

| Semeno | Verze | Obyvatel 1. 1. 2002 | Reálný růst za rok 2001 | Nepokrytá poptávka po jídle za rok 2001 | Porušení účetních a dalších kontrol |
|---:|---|---:|---:|---:|---:|
| 2000 | Původní | 6 330 991 840 | 3,011 % | 0,150 % | 2 |
| 2000 | Upravená | 6 329 699 560 | 3,032 % | 0,162 % | 0 |
| 42 | Původní | 6 331 091 800 | 3,411 % | 0,065 % | 1 |
| 42 | Upravená | 6 329 804 705 | 3,516 % | 0,080 % | 0 |

[Párové srovnání](economy-scores.csv) obsahuje 8 302 společných pozorování s dostupnou referencí. U každého ukazatele používá funkci `scores` z `world_metrics.py`. Kombinuje medián absolutní chyby, 90. percentil a velikost systematické odchylky se stejnou normalizací jako ostatní kalibrační nástroje. Nižší skóre znamená menší chybu. Sloupec `review` označuje nárůst nad mez podle `guard` při toleranci 0,03. Indexy se základem v prvním roce nejsou v tomto roce nezávislým testem.

| Rok | Původní průměr skóre | Upravený průměr skóre | Ukazatele nad mezí pro revizi |
|---:|---:|---:|---|
| 2000 | 0,19850 | 0,20373 | vývoz |
| 2001 | 0,49685 | 0,48491 | dluh |

V pěti kolech kalibrace jsme upravili mimo jiné financování prvních objednávek a zachování zavedených obchodních vztahů. U menších dodavatelů váha výchozích vztahů postupně klesá s přibývajícími měsíci obchodní historie. Při obnově zaměstnanosti v těžebních ekonomikách se uplatňují příjmy z vývozu, riziko a dostupnost financování.

- **Vývoz.** U obou semen se v prvním roce prohloubilo podhodnocení. Medián absolutní chyby přes obě semena vzrostl z 6,47 % na 7,52 %. V roce 2001 naopak klesl z 10,66 % na 9,20 %. Skóre vývozu v roce 2001 se zlepšilo z 0,6180 na 0,5365.
- **Veřejný dluh vůči HDP.** V roce 2001 se medián absolutní chyby přes obě semena mírně zlepšil ze 7,04 na 7,01 procentního bodu. Větší chyby u části zemí ale zhoršily celkové skóre z 0,7421 na 0,7675. Mezi země s nárůstem chyby v obou bězích patří Konžská republika a Sierra Leone.

Dvouletý výsledek neověřuje dlouhodobý vývoj ani četnost vzácných krizí. Dílčí rozdíly v nezaměstnanosti, dostupnosti potravin a obchodu je třeba číst spolu s výchozími podmínkami. Kalibrace nemění národní hodnoty podle výsledného pořadí zemí.

### Zopakování

Spusť následující příkazy z kořene repozitáře jednou na původní a jednou na upravené verzi. V obou případech ulož výsledky do samostatné složky. Pro původní neúspěšný audit zachovej také jeho návratový kód a diagnostiku.

```bash
dotnet build WorldSim.slnx -c Release
for seed in 2000 42
do
  dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll audit-all data/scenarios/00-world.json 731 "$seed" --calibration free > "$seed.json"
done
```

Poté nad uloženými běhy spusť kontrolu a párové srovnání.

```bash
python3 scripts/world-autonomy-report.py --reports after/*.json --out results
python3 scripts/compare-economic-autonomy.py --before before/*.json --after after/*.json > economy-scores.csv
```
