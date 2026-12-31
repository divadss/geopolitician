# Devizové rezervy, dovoz a produktivita ve World 2000

Navazujeme na [kalibraci zemědělských ekonomik a vývozců surovin](world-agrarian-exporters.md) v revizi `208db53`. Výchozí svět, srovnávací řady i kontrolní limity zůstaly stejné. Nové parametry vstupují do běžné měsíční uzávěrky. Simulace nečte historické výsledky z validačního panelu. Období rozvoje ložisek a mimořádné příděly MMF mají historické termíny, takže jde o zpětnou kalibraci.

Na toto měření navazuje [další kalibrace dovozu, obnovy bolivijských rezerv a produktivity Kuvajtu](world-imports-liquidity.md).

## Rozdíl mezi hrou a měřením

Datované etapy bolivijských a kazašských ložisek, pokles výkonu kuvajtských polí, brazilský odběr plynu a změny podílu zahraničních investic při stavbě bolivijských plynovodů se používají pouze při historickém srovnání. V běžné hře vychází průzkum z podmínek v ložisku a financování. Získané zásoby potřebují [provozuschopné vrty](../ENERGY.md). Datum ve skutečné historii žádný vrt neotevře.

Stejnou podmínku mají zvláštní nákupy a prodeje deviz pro Bolívii, čerpání úvěru v prosinci 2025 a mimořádné příděly práv čerpání pro Zimbabwe v letech 2009 a 2021. Dříve přijaté závazky a zůstatky z uložené hry se dále vypořádávají. Pro dobu platnosti vládních devizových opatření rozhoduje skutečný měsíc hry.

## Měření

[Roční srovnání](world-fields-trade-comparison.csv) uvádí u každé jednotlivé země referenci a oba výsledky. U skupin jsou místo jednotlivých hodnot mediány podepsaných a absolutních procentních chyb. Počty zlepšení a zhoršení vycházejí ze změny absolutní chyby nad 10⁻⁸ procentního bodu. Záporná chyba znamená podhodnocení. Vždy párujeme stejné země, roky, jednotky a reference. Chybějící údaje nevstupují do výsledku.

- [Rezervy bez zlata](https://data.worldbank.org/indicator/FI.RES.XGLD.CD) jsou stav na konci roku v milionech běžných USD. Pro Bolívii a Zimbabwe uvádíme průměr absolutních rozdílů v těchto jednotkách. Procentní chyby při téměř vyčerpaných rezervách silně kolísají.
- [Reálný HDP na zaměstnanou osobu](https://data.worldbank.org/indicator/SL.GDP.PCAP.EM.KD) má v každé zemi v roce 2000 index 100. U Kazachstánu a Kuvajtu porovnáváme průměr absolutních rozdílů v bodech indexu.
- [Dovoz zboží a služeb](https://data.worldbank.org/indicator/NE.IMP.GNFS.CD) porovnáváme za celý rok v běžných USD. U skupin počítáme průměr ročních mediánů absolutní procentní chyby. Každý rok má stejnou váhu. Skupiny určuje [výchozí zařazení zemí](../../src/WorldSim.Core/NationalReview.cs).
- Souhrn používá roky 2001–2025. Pro rezervy Zimbabwe končí reference v roce 2024. V souboru je také základní rok 2000.

## Výsledky

Průměrná absolutní odchylka v bězích s počátečními hodnotami generátoru událostí 2000 a 42 klesla ve všech čtyřech případech. Každé nastavení má stejnou váhu.

| Země a jednotka | Původně | Po změně | Snížení chyby |
|---|---:|---:|---:|
| Bolívie, mil. USD | 3 619 | 1 240 | 65,7 % |
| Zimbabwe, mil. USD | 2 152 | 152 | 92,9 % |
| Kuvajt, body indexu | 34,48 | 6,95 | 79,9 % |
| Kazachstán, body indexu | 39,41 | 6,05 | 84,6 % |

| Průměr ročních mediánů absolutní chyby | Běh 2000 před | Běh 2000 po | Běh 42 před | Běh 42 po |
|---|---:|---:|---:|---:|
| Dovoz zemědělských ekonomik | 34,63 % | 34,01 % | 33,65 % | 33,21 % |
| Rezervy zemědělských ekonomik | 54,32 % | 54,44 % | 55,31 % | 54,72 % |
| Produktivita vývozců surovin | 22,53 % | 18,10 % | 21,86 % | 17,92 % |

U dovozu se zlepšilo 1 501 z 2 454 srovnatelných pozorování za jednotlivé země, roky a běhy. Průměr ročních mediánů podepsané chyby se posunul z −21,35 % na −17,11 %. Absolutní chyba klesla z 34,14 % na 33,61 %. V roce 2024 zůstává u poloviny zemědělských ekonomik absolutní chyba kolem 50 % nebo vyšší. U rezerv celé skupiny se jeden běh mírně zhoršil.

### Kde se model stále rozchází s historií

| Ukazatel a rok | Reference | Běh 2000 po | Běh 42 po |
|---|---:|---:|---:|
| Bolívie, rezervy 2024 v mil. USD | 87 | 62 | 189 |
| Bolívie, rezervy 2025 v mil. USD | 580 | 26 | 187 |
| Zimbabwe, rezervy 2024 v mil. USD | 261 | 203 | 169 |
| Kuvajt, produktivita 2025 | 62,5 | 76,2 | 76,1 |
| Kazachstán, produktivita 2025 | 286,6 | 263,1 | 263,3 |

Bolívie v obou bězích nedosáhla vrcholu rezerv z roku 2014 ani obnovy v roce 2025. U Zimbabwe přetrvává nadhodnocení během propadu roku 2020. V Kuvajtu už je v roce 2025 chyba počtu obyvatel pod 1 %, ale reálný výstup na zaměstnance stále převyšuje referenci přibližně o 22 %. V Kazachstánu přetrvává v roce 2025 podhodnocení počtu obyvatel zhruba o 10 % a produktivity o 8 %. Dva běhy ukazují citlivost na události jen v omezeném rozsahu.

Oba běhy prošly měsíčními kontrolami. Historický běh 2000 splnil původní limity pro 1 790 dvojic země a ukazatele v roce 2004 i 258 souhrnných kontrol do roku 2025. Prvních pět let jsme navíc ověřili s hodnotami generátoru 2000 a 2026. V samostatném pětiletém běhu 2000 se všech 12 870 řádků výsledků po zemích shoduje s odpovídajícím úsekem dlouhého běhu.

## Podklady a modelové předpoklady

### Bolívie

[OWID Energy](https://github.com/owid/energy-data) uvádí roční těžbu plynu 31 TWh v roce 2000, 204 TWh v roce 2014 a 119 TWh v roce 2024. Spotřeba plynu v Brazílii vzrostla z 97 na 407 TWh do roku 2014. [Čistý příliv přímých investic](https://data.worldbank.org/indicator/BX.KLT.DINV.WD.GD.ZS?locations=BO) přesahoval do roku 2002 osm procent HDP. V roce 2004 činil 0,75 %, v období 2006–2014 převážně 2–4 % a od roku 2018 většinou pod 1 %. [MMF v roce 2025](https://www.imf.org/en/publications/cr/issues/2025/06/02/bolivia-2025-article-iv-consultation-press-release-staff-report-and-statement-by-the-567384) popsal klesající těžbu a téměř vyčerpané použitelné devizy. Použitelné devizy a statistika rezerv bez zlata se liší.

- [Rozvoj ložisek](../../src/WorldSim.Simulation/FieldDevelopment.cs) může v letech 2000–2014 zpřístupnit až 2 700 TWh a přidat pětinásobek výchozího měsíčního toku ke kapacitě. Následuje dodatečný útlum kapacity o 0,6 % měsíčně. Od roku 2005 se během osmi let zvyšuje poptávka přímých odběratelů v Brazílii až o 85 %. Dodávky závisí na volné kapacitě plynovodů a odběru.
- Poptávka po zahraničním kapitálu při výstavbě, po dokončení plynovodů, při rozvoji těžby a během provozu používá 100 %, 14 %, 42 % a 12 % úvodní intenzity. Přímé investice závisejí také na nabídkách investorů, riziku a dostupnosti financování. Záporné čisté přílivy z historie nepřepisujeme do hrubých objednávek.
- Od roku 2005 smí centrální banka při budování rezerv směnit navíc až 8 % měsíčního vývozu podle důvěry a rozšířit cíl krytí o pět měsíců. V letech 2015–2018 tato podpora postupně končí. Při nekrytém schodku roste podíl měnové intervence až na 68 % finanční mezery. Pro běžný prodej deviz se uvolní nejvýše menší z hodnot 10 % zásoby a 12,5 % obvyklého měsíčního dovozu. Pokud původní pravidla umožňují mimořádný zásah vyšší, zůstává zachován. Skutečná intervence vychází z finančních toků.

### Zimbabwe

[MMF](https://www.imf.org/en/publications/cr/issues/2025/10/02/zimbabwe-2025-article-iv-consultation-press-release-staff-report-and-statement-by-the-570887) popisuje silnou dolarizaci, nízké rezervy a omezený přístup k oficiálnímu financování. Po měnovém kolapsu, při kumulativním cenovém násobku alespoň 100, pracuje centrální banka s 3,4 % běžného cíle krytí a omezenými nákupy. Soukromá dolarová hotovost zůstává mimo oficiální rezervy.

[Finanční pozice u MMF před přídělem v roce 2009](https://www.imf.org/external/np/fin/tad/exfin2.aspx?memberkey1=1085&date1key=2009-07-31) a [po něm](https://www.imf.org/external/np/fin/tad/exfin2.aspx?memberkey1=1085&date1key=2009-09-30) dává po odečtení vázané části 261,98 milionu SDR. V roce 2021 mezi [červencem](https://www.imf.org/external/np/fin/tad/exfin2.aspx?memberkey1=1085&date1key=2021-07-31) a [srpnem](https://www.imf.org/external/np/fin/tad/exfin2.aspx?memberkey1=1085&date1key=2021-08-31) přibylo 677,44 milionu SDR. Pro přepočet v srpnu obou let používáme přibližně 1,56 a 1,42 USD za SDR.

V tomto pilotu evidujeme příděly u dolarizovaného Zimbabwe. Příděl vstoupí do rezerv s protizápisem na finančním účtu. Od dalšího měsíce lze čerpat nejvýše zůstatek přídělu a až 1,8 % měsíčního dovozu. U prvního přídělu se při poklesu zásoby z 215 na 140 milionů USD tempo postupně sníží na 12 % původní sazby. Odpovídá to pomalejšímu čerpání po roce 2012. MMF evidoval [93,03 milionu SDR koncem roku 2012](https://www.imf.org/external/np/fin/tad/exfin2.aspx?memberkey1=1085&date1key=2012-12-31) a [80,58 milionu koncem roku 2016](https://www.imf.org/external/np/fin/tad/exfin2.aspx?memberkey1=1085&date1key=2016-12-31). Od roku 2021 počítáme s čerpáním do 5 % měsíčního dovozu. Proměnná `DrawingRightsUsd` je část celkových rezerv v USD podle kurzu při alokaci. Pozdější kurzové přecenění SDR a jejich úročení nejsou v modelu.

### Zemědělské ekonomiky

[Objednávky](../../src/WorldSim.Simulation/WorldEngine.Commerce.cs) se mohou rozšířit po pěti letech fungování trhu. Používáme poměr vývozu k dovozu za poslední uzavřený rok a krytí dovozu rezervami. Při vývozu do 35 % dovozu nebo krytí do jednoho měsíce nevznikne další objednávka. Účinek se nasytí při 75 % a čtyřech měsících. Velikost dále závisí na dosavadních dodavatelích, investicích a otevřenosti. Předpokládáme, že pořizování vybavení může předcházet úplnému rozvoji dodavatelské sítě. Místo podílu vyspělosti sítě `m` proto u objednávek používáme `m × (2 − m)`. Strop podílu dodatečných objednávek na výstupu činí 26 %. Zpracovatelé mohou rozšířit síť obchodu v obou směrech o pětinásobek tohoto podílu vážený pokrytím vstupů v předchozí uzávěrce. Objem konečného obchodu dále omezuje párování, financování a dostupnost zboží.

### Kazachstán

V původním běhu se zásoby ropy vyčerpaly na konci roku 2016. Podle [EIA](https://www.eia.gov/international/content/analysis/countries_long/Kazakhstan/) byly k lednu 2018 prokázané zásoby zhruba 30 miliard barelů. V prosinci 2017 těžil Kašagan kolem 225 tisíc barelů denně. Výchozí zásoba 9 180 TWh se nemění. V letech 2005–2017 lze postupně zpřístupnit dalších 49 000 TWh včetně náhrady mezitím vytěžené ropy. V letech 2017–2019 se může přidat kapacita ve výši 36 % výchozího toku. Od roku 2015 započítáváme měsíční útlum starších polí 0,16 %. Přírůstky závisejí na financování a cenách. Těžba odečítá fyzicky vytěžený objem a do tržeb vstupuje uskutečněný prodej.

### Kuvajt

[Pracovní síla](https://data.worldbank.org/indicator/SL.TLF.TOTL.IN?locations=KW) vzrostla z 910 204 v roce 2000 na 2 927 890 v roce 2025. Roční těžba ropy podle OWID rostla mnohem pomaleji, z 1 278 TWh v roce 2000 na 1 521 TWh v roce 2024. Údržba zralých polí od roku 2006 snižuje čistý přírůstek kapacity o 0,26 % měsíčně.

Po skončení pozorovaných migračních toků vychází [nábor](../../src/WorldSim.Simulation/MigrationMarket.cs) z volných pracovních míst až v pěti náborových kolech ročně. S růstem počtu obyvatel se nábor zpomaluje. Dále platí omezení podle zaměstnanosti, dostupné energie, financování, bytů a vstupu do země. U kladné čisté migrace zohledňujeme vyšší účast nově příchozích na trhu práce. Úprava činí 0,74 jednotky základu pracovní síly na osobu před použitím výchozí míry účasti, maximálně 32 % věkově přepočteného základu. Nemění počet obyvatel ani základ důchodů. Dodatečná práce má omezený vliv na produkci při daném výkonu vrtů.

## Zopakování kontroly

Ve výchozí revizi a potom v upraveném stromu sestavte CLI v konfiguraci Release. Nastavte `out` pokaždé na jinou složku a spusťte stejné dvojice kontrol.

```bash
dotnet build src/WorldSim.Cli -c Release
python scripts/world-validation.py --years 26 --seed 2000 --out "$out/2000" --baseline docs/calibration/world-results-2025.csv
python scripts/world-validation.py --years 26 --seed 42 --out "$out/42"
python scripts/world-validation.py --years 5 --seed 2000 --out "$out/short" --baseline docs/calibration/world-baseline-2004.csv
python scripts/world-validation.py --years 5 --seed 2026 --out "$out/2026"
```

Dlouhé běhy ověřte proti sobě pomocí cest `before` a `after` k oběma výstupům.

```bash
python scripts/world-ensemble.py --reports "$after"/{2000,42}/audit.json \
  --before "$before"/{2000,42}/audit.json --out "$after/paired"
```

Pro jednotlivé země spojte řádky v `countries.csv` podle identifikátoru, roku a ukazatele. Pro skupiny použijte `peer-errors.csv` a shodný soubor z podsložky `before`. Členství ve skupině pro počty zlepšení a zhoršení uvádí pole `peers` v ročním vzorku `audit.json`.
