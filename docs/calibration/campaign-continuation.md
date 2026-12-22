# Příprava a pokračování vojenských operací

Navazuje na [kalibraci nasazení a ztrát](campaign-depth.md). Všech pět pravidel běží při běžném denním kroku World 2000. Nevyžadují zásah hráče ani zvláštní rozkazy pro konkrétní zemi.

## Rozhodování simulace

1. **Soustředění sil.** Při diplomatické krizi, dlouhodobém napětí nebo čerstvém vyhodnoceném varování může dosud neválčící země se schváleným rozpočtem vyslat jeden pozemní oddíl k vlastní hranici. Pro vzdálenou zemi hledá domácí přístav. Varování se může opírat i o sdílenou zprávu. Hra vyžaduje přípravu příslušné služby, spolehlivost nejméně 65 a stáří do 14 dní. Přesun smí zahrnout nejvýše čtvrtinu původní jednotky, 6 % aktivního vojska a 35 % denní přepravní kapacity. Po cestě platí omezení pohybu, dopravy i výdajů. Při uklidnění situace se oddíl vrací. Při vyhlášení války musí na frontu skutečně dorazit.
2. **Nová fronta.** Po skončení bitvy probíhá týdenní a měsíční kontrola cílů, přístupových tras a politické podpory. Pro jiný hraniční přechod musí být na obou stranách státy, které proti sobě stále válčí. Po porážce se čeká nejméně 42 dní, opakovaný pokus v témže regionu nejméně 60 dní. Původní bitva zůstává uzavřená. Nová má vlastní identifikátor i statistiky. Pro jeden region jsou v tomto rozhodnutí přípustné nejvýše dva pokusy v rámci války.
3. **Zámořské zásobování.** Příslušná trasa se rozvíjí po dodání techniky a dvou týdnech provozu. Při dobrém zásobování roste její přínos dalších 90 dní. Při výpadcích klesá. Rozvinutá trasa snižuje nároky na přepravu zásob, zatímco rozpočet se počítá za všechny vojáky. Výhoda zůstává v zásobovaném regionu. Nakládka lidí a techniky dál spotřebovává běžné kapacity lodí, letadel a terminálů.
4. **Postup po vítězství.** Po nejméně deseti dnech může vítěz využít ovládnutou a zásobovanou oblast pro zahájení sousední bitvy. Vyžaduje se skutečná okupace, přístup pro vojáky i zásoby, dostatek munice a pokračující politický cíl. Výsledek koaličního střetu sám o sobě nezakládá územní nárok. U historických válek bez identifikovaného iniciátora se nový útočný cíl automaticky nedoplňuje.
5. **Mandáty.** Od 14. dne po skončení příměří může vláda oprávněná pokračovat v obraně udržet existující domácí mandát, pokud protivník má oprávnění obnovit útok a trvá na nesplněném cíli. Není tím povolena nová ofenziva do cizí země. Jestliže všechny fronty nejméně 90 dní po vypršení příměří čekají na oprávnění, vláda bez nového mandátu přehodnotí vyjednávací pozici. Při nízké podpoře nebo vysokém vyčerpání snáze připustí dohodu. Stále musí proběhnout jednání. Neuskutečněné místní koaliční nasazení bez oprávnění a bez posil na cestě lze uzavřít po 60 dnech.

Číselné prahy jsou parametry simulace. Kontrolní války vyhlášené přímo při vytvoření světa nemají žádné předválečné dny. Přípravu, odvolání rozkazu a možnost obnovení světa proto ověřují také [samostatné testy](../../tests/WorldSim.Tests/WorldIntegrationTests.CampaignContinuation.cs).

## Opakování měření

```sh
dotnet build src/WorldSim.Cli -c Release
python3 scripts/ground-calibration.py --quick --jobs 3 --out .local/continuation --baseline docs/calibration/campaign-depth-results.csv
python3 scripts/ground-calibration.py --joint-seeds 42 17 81 22 --jobs 2 --out .local/continuation-joint --baseline docs/calibration/campaign-depth-results.csv
```

[Souhrny běhů](campaign-continuation-results.csv) a [rozdíly proti minulé verzi](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/campaign-continuation-effects.csv) vznikají spojením příslušných tabulek z obou dávek. Každý řádek se páruje podle států, délky testu a hodnoty generátoru. Při vyhlášení války Ruska proti USA vstupuje Čína před prvním krokem. Další vývoj určuje simulace.

## Naměřené výsledky

V úvodní verzi po změně zásobování se do polské bitvy nedostala žádná ruská pozemní jednotka. Při rozdělování zbývající kapacity se účtovalo celé přepravní místo za každého vojáka na rozvinuté zámořské trase. Po sjednocení přepočtu už 1. dubna mířilo do Pomořského vojvodství 5 292 ruských vojáků. První květnový výkaz zaznamenal v místě 4 852 ruských vojáků a 1 231 na cestě. Předběžná verze není v souhrnech.

| Hodnota generátoru | Trvání války ve dnech | Bojiště na souši | Dny kontaktu | Pozemní úmrtí | Vojenská úmrtí celkem |
| ---: | ---: | --- | ---: | ---: | ---: |
| 2000 | 784 | Severní Mariany a Polsko | 227 | 2 057 | 24 947 |
| 42 | 574 | Severní Mariany a Polsko | 232 | 2 233 | 24 877 |
| 17 | 630 | Severní Mariany | 174 | 451 | 22 007 |
| 81 | 721 | Norsko a Polsko | 147 | 914 | 22 574 |
| 22 | 693 | Polsko | 153 | 1 843 | 25 831 |

V hlavním běhu skončila válka 23. února 2002 příměřím pod dohledem. Všech 159 dní polské bitvy se překrývalo s boji na Severních Marianách. Obránce uspěl v obou případech. V dalších 556 dnech nebyla otevřená žádná pozemní fronta. V měsíčních výkazech po uzavření těchto front chybělo Rusku oprávnění k nové ofenzivě. Maximální počet osob nasazených v celé kampani vzrostl u USA z 84 832 na 113 188 a u Ruska ze 78 902 na 88 074. Ruské maximum na souši ale kleslo z 33 338 na 10 939.

U pěti společných válek klesl medián vojenských úmrtí z 28 548 na 24 877. Pokles pozemního mediánu z 5 377 na 1 843 je výraznější. Změnilo se složení bojišť, počet účastníků i riziko na osoboden. V hlavním běhu bylo 4,47 milionu osobodnů v přímém kontaktu proti 5,39 milionu před úpravou. Početní převaha v celé kampani sama o sobě neurčuje počet vojáků v přímém pozemním střetu. Tyto výsledky nejsou předpovědí skutečné války.

V rusko-ukrajinském scénáři zůstalo 205 dní kontaktu a 11 796 vojenských úmrtí. Politické přehodnocení přiblížilo dohodu z 27. října na 27. ledna 2001. Čekání po vypršení příměří kleslo z 390 na 117 dní. Další boj nenařídila ani jedna vláda. U všech 11 kontrolních běhů mimo společnou válku zůstaly při stejném nastavení počty vojenských úmrtí stejné. Historický případ Etiopie a Eritreje začíná už probíhajícím konfliktem bez určeného iniciátora. Nadále vychází pouze 14 dní pozemního kontaktu.

Při hodnocení je důležité odlišit možnosti plánovače od četnosti jejich využití. Obnovu fronty po porážce a pokračování z obsazeného regionu ověřují řízené testy s aktivním mandátem. V pěti společných válkách samotné uzavření bitvy k takovému rozhodnutí nestačilo.
