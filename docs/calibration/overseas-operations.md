# Rozsah zámořních operací ve World 2000

## Co brzdilo přepravu

U výsadků do již pojmenované bitvy se stejný počáteční strop 4 500 × 0,65 vztahoval na nasazené vojáky i na všechny konvoje na cestě. Při nulovém počátečním poměru námořních sil tak přes různě velká pobřeží mohlo vyrazit celkem 2 925 lidí. V prvním běhu USA–Irák trvala samotná plavba z oblasti New Yorku 29 dní. Nové kapacity vznikaly teprve po vylodění, kdy k nim další posily musely znovu přeplout oceán.

## Jak se nyní rozhoduje

- Plánovač používá pro zaměřené pobřeží [profil vykládky](landing-coasts.md), tuny denní spotřeby na osobu, dostupnost dopravní sítě a podíl koaličních partnerů. Na začátku ponechá 40 % udržitelné kapacity jako rezervu. V prvních čtrnácti dnech postupně přechází k naměřenému zásobování. Původní obecný strop zůstává pro trasu bez vyčíslené kapacity pobřeží.
- Každá kolona potřebuje dostatek lidí na domácí základně, financování, volnou trasu k terminálu, čas na nakládku a volná plavidla. Po naložení může z téhož přístavu vyjet další kolona. Velikost dostupného loďstva omezuje souběh plaveb. Lodě zůstávají rezervované i na zpáteční cestu.
- První vlnu omezují vlastní výsadkové prostředky. S rozvojem pobřeží mohou přibývat převozy z pronajatých plavidel. Molo po dvanácti pracovních dnech dovoluje využít jejich větší část. Civilní kapacitu dále omezuje doprovod a dostupnost vojenských plavidel. Malá přístaviště neposkytují velkoobjemový pronájem.
- Vstup do boje o přístav sám neodemkne jeho plnou zásobovací kapacitu. Do zajištění přístavu mohou ženisté rozvíjet náhradní zásobování přes okolní pobřeží. Každé samostatné předmostí koalice musí vykázat vlastní práce, přítomné síly a funkční zásobování. Námořní střety mění kontrolu trasy i v operaci zahájené u již existující pozemní fronty.
- Zásobovací lodě mohou vyplout za plně naloženou kolonou s určeným cílem, pokud plavba přesáhne čtrnáctidenní zásobu. Náklad se odečte od už zaplaceného přídělu. Má vlastní termín příjezdu a podléhá ztrátám i frontě na vykládku. Plovoucí záloha bez určeného výsadku na břehu sklad nevytváří.
- Denní kapacitu vykládky sdílejí oddíly i spojenci. Zvlášť se sledují osoby, technika a spotřební materiál. U otevření nové fronty se po týdnu konsolidace každý den přehodnotí přísun dalších vln. Blokáda nebo nedostatečné zásobení ho mohou zastavit. Část mužstva zůstává na moři jako záloha.
- U dvoustranného pohraničního střetu s jedinou frontou, nízkými ztrátami a nízkým ohrožením nestačí samotné velikosti národních armád k rozšíření války. Platí pro cíl oslabení protivníka bez územních požadavků. Přezkum zohledňuje změnu cíle, rozšíření bojů, stagnaci a ohrožení státu.

## Ověření

Obě série používají plnou simulaci s denním krokem od 1. ledna 2000. Běhy začínají vyhlášením války ze stavu scénáře. V koaliční zkoušce vstupuje Čína na straně Ruska. Jedna série obsahuje jedenáct běhů včetně dvou délek války USA–Irák a dvou variant terénu. Varianta 2025 mění technologii letectva a dronů při původním výchozím stavu světa.

```sh
dotnet build WorldSim.slnx -c Release
python3 scripts/field-equipment.py --out /tmp/overseas-17 --seed 17 --jobs 3
python3 scripts/field-equipment.py --out /tmp/overseas-42 --seed 42 --jobs 3
```

[Srovnání po jednotlivých bězích](overseas-operations.csv) vychází z denních záznamů před změnou a po ní. Sloupce s příponou `firstBeach`, `peakBeach` a `peakGround` uvádějí za danou zemi první zaznamenanou sílu dopravenou po moři, nejvyšší současný stav takto dopravených jednotek a nejvyšší stav na všech pozemních frontách. Započtou se až na místě. Technika může dorazit později. Zbývající ukazatele včetně příchodů posil a ztrát platí pro celou válku. V obou řádcích koalice se proto opakují a nesčítají se.

Pro kontrolu návazných vln lze oba scénáře USA–Irák prodloužit na 140 dní. U obou běhů se ověřuje i shoda denních stavů nasazení s prvními 83 dny kratší zkoušky.

```sh
for seed in 17 42
do
  dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll front-audit data/scenarios/00-world.json 140 "$seed" --losses USA IRQ > "/tmp/overseas-$seed/iraq-140.json"
done
```

## Výsledky

Tabulka uvádí nejvyšší současný počet vojáků dopravených po moři a přítomných na pozemní frontě. V koaliční válce jsou oddělené řádky pro Rusko a Čínu. Jejich maxima mohou nastat v různé dny.

| Strana a scénář | Dní | Série 17 před | Série 17 po | Série 42 před | Série 42 po |
|---|---:|---:|---:|---:|---:|
| USA v Iráku | 45 | 2 888 | 14 141 | 2 897 | 12 787 |
| USA v Iráku | 83 | 2 888 | 20 906 | 2 897 | 39 817 |
| USA v Iráku | 140 | — | 49 331 | — | 44 346 |
| Čína na Tchaj-wanu | 120 | 8 040 | 70 638 | 8 005 | 93 892 |
| Rusko v koaliční válce proti USA | 180 | 16 033 | 31 068 | 2 062 | 16 708 |
| Čína v koaliční válce proti USA | 180 | 2 689 | 20 577 | 2 110 | 18 769 |

Pro 140 dní chybí měření před změnou. V sérii 17 se americké síly poprvé objevily na frontě 10. února v počtu 7 274 osob. V sérii 42 to bylo 7. února v počtu 6 446 osob. Ke konci 140. dne zůstalo na frontě 49 176 a 41 756 osob. Dalších 35 675 a 14 453 osob na cestě je ve výkazu vedeno zvlášť.

V každé ze dvou koaličních válek trval pozemní kontakt celkem 143 dní. V sérii 17 byly současně aktivní až čtyři fronty, v sérii 42 dvě. Obě strany dohromady vykázaly 10 360 a 7 014 vojenských úmrtí na pozemních frontách a 17 415 a 13 233 vojenských úmrtí celkem. Počet příchodů posil po moři dosáhl 70 894 a 66 304. Při opakovaném přesunu se jednotka může v součtu příchodů objevit vícekrát.

## Hranice interpretace

Kapacita výsadkových prostředků je modelový přepočet z dostupnosti loďstva. Koeficient 2 200 vyjadřuje místa včetně ekvivalentní zátěže technikou na jednotku ukazatele `Fleet`. Tento ukazatel závisí na odmocnině počtu provozuschopných hladinových lodí, připravenosti a zásobách. Hra neeviduje samostatné plány plavby jednotlivých plavidel. I po dokončení mola může civilní přeprava přidat nejvýše dvojnásobek vlastní výsadkové kapacity, snížený podle doprovodu. U přístaviště bez údaje o osobní dopravě se jako denní základ počítá 1 000 míst, u nákladního přístavu 40 000. Armáda může využít nejvýše čtvrtinu základu. Tyto převody a časové prahy jsou parametry modelu.

Válka USA s Irákem začíná bez historického předchozího soustředění sil v Perském zálivu. Test měří schopnost vytvořit a zásobovat předmostí po vyhlášení války. Přímé srovnání prvních 45 dní s invazí z roku 2003 by směšovalo dobu přepravy a dobu vlastní pozemní operace. Obdobně se mandát, složení sil a geografický rozsah střetu Indie s Pákistánem mohou lišit od Kargilu roku 1999. Dvě série slouží ke kontrole mechanismu a citlivosti na změnu náhodného průběhu. Pro odhad pravděpodobnosti vítězství by bylo zapotřebí více běhů a podrobnější podklady o výsadkových kapacitách.
