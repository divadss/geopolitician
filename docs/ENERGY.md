# Energetika ve World 2000

V profilu země otevřete **Energetika**. Před první uzávěrkou je k dispozici výchozí roční mix. Poté přehled uvádí poslední dokončený měsíc. Výběr regionu doplní místní bilanci. V části **Obchod s energiemi a trasy** lze vybrat komoditu a zobrazit na mapě dovoz a vývoz. Šipky v seznamu ukazují směr vůči vybrané zemi. U LNG jde o odeslané zásilky. Výběr mění zobrazení, rozhodování vlád a provoz sítí probíhají automaticky.

Žebříčky obsahují výrobu a přeshraniční přenosy elektřiny, spotřebu na osobu, cenu, soběstačnost, náročnost na jednotku reálného produktu, podíl jádra a obnovitelných zdrojů, nedodanou elektřinu, těžbu tří paliv a energetickou chudobu. Nižší hodnota energetické náročnosti znamená úspornější výrobu. Údaje z výchozího roku se do uzavřených měsíců nezapočítávají. Starší uložené hry otevřou fyzické účty při další uzávěrce.

## Historické podklady

- [Our World in Data Energy Data](https://github.com/owid/energy-data) a [popis jednotlivých řad a jejich původu](https://github.com/owid/energy-data/blob/master/owid-energy-codebook.csv). Použit je pouze rok 2000. Zdrojový [CSV](https://raw.githubusercontent.com/owid/energy-data/master/owid-energy-data.csv) měl při zpracování SHA-256 `266f2e2baad7975351bc9bb4aa061d22b1da9fe4c47d51d2ac6071e01e171f76`. Obsah průběžně aktualizovaného zdroje se může změnit.
- [Pilot Eurostatu](../data/research/inbox/m5-energy-balances/pilot-eu-energy-balances-and-electricity-flows-1999-2001/packet.json) má pro Česko, Slovensko, Polsko, Německo, Švédsko a Norsko přednost pro hrubou výrobu elektřiny. Součet v GWh se převádí na TWh. Z obnovitelných zdrojů se odečte již započtená voda, vítr a slunce. Nerozlišený zbytek je připojen k ropě a ostatním zdrojům.
- Příkaz `python3 scripts/energy-opening.py cesta/k/owid-energy-data.csv` vytvoří [offline katalog](../data/catalogs/energy-2000.json). Šest zemí má výrobu z pilotu, 178 z OWID. Pro 14 dalších zemí včetně záznamů s nulovou poptávkou se odhaduje roční poptávka z obyvatel a příjmu na obyvatele. Odhad výroby počítá s vyšším dovozem v malých enklávách. Při chybějících řadách těžby nevzniká automaticky domácí těžba.
- U 120 zemí je rozdělení spotřeby paliv dopočteno z primární spotřeby, mixu a dostupné těžby. Minimální vstupy elektráren vycházejí z účinnosti 37 % pro uhlí, 45 % pro plyn a 34 % pro ropné produkty. Výchozí světový součet výroby v katalogu je 15 221,49 TWh.

## Pravidla modelu a odhady

1. Měsíční účet každého paliva zachovává počáteční zásobu, produkci, dovoz, vývoz, užití a konečnou zásobu. Těžbu omezuje kapacita a zbytek ložiska po průzkumu. Členové modelové skupiny vývozců ropy s výchozím složením z roku 2000 mají cenově závislou kvótu a různou disciplínu. Při rafinaci přechází do produktů 92 % energie vstupní ropy. Do přímé poptávky se znovu nepřičítá palivo elektráren.
2. Dlouhodobé smlouvy se odbavují před okamžitými objednávkami. Rozhoduje dostupný přebytek po domácí spotřebě a rezervách, dopravní vazby, omezení obchodu a závislost na dodavatelích. Plyn putuje potrubím nebo přes přístavy. Zásilka LNG obsadí kapacitu společné lodní přepravy a dorazí při příští uzávěrce. Přepravní sazby a průchod přes třetí stát vstupují do nákladů. Tranzitní tržby jsou informativní položka v milionech USD.
3. Pro každou technologii se vede souhrnná skupina elektráren s reprezentativním regionem. Jde o odhady rozložení, stáří a provozní kapacity vyjádřené v TWh za měsíc. Model zahrnuje údržbu, odstavování, čas výstavby, cenu paliv, technologické učení, finance a program vládních stran. Odhad počtu pracovních míst je součástí energetického přehledu. Přesměrování objednávek probíhá v rámci existujícího investičního rozpočtu.
4. Výroba a dovoz elektřiny společně s vybitím pokrývají dodávky, vývoz, ztráty, nabíjení a nevyužitou výrobu. Účinnost přečerpávání je 77 %, baterií 89 %. Rozdělení hrubé poptávky respektuje příjmy, počet obyvatel, průmysl, sezónu, počasí a úspory. Kapacita místního připojení omezuje odběr ze společné sítě. Přenosy se v rámci země vyrovnají. Počasí, průzkum a havárie vycházejí z reprodukovatelného losování.
5. Cenový index má základ 1. Složky v přehledu vysvětlují odchylku od základu. Světové ceny paliv vstupují do nákladů ekonomiky, místní ceny do cen výrobců a kupní síly. Cenovou podporu nesou státní transfery. Nedodávky snižují využitelnou kapacitu a spokojenost. Koncentrace dodavatelů je součet čtverců podílů na dovozu. Vládní zájem o partnery vychází z uskutečněných nákupů.
6. Dosavadní smluvní jednotky ekonomiky mají vlastní peněžní ocenění a zůstávají oddělené od TWh. Jejich zásoby nelze považovat za akumulovanou elektřinu. Fyzické toky se podruhé nepřičítají do HDP. Při vzniku nového státu se fyzické zásoby a rozestavěné kapacity dělí podle podílu obyvatel. Pro sítě se používá územní členění scénáře včetně nových států. Dočasná změna správy regionu nemění vlastníka celé elektrárenské soustavy.

Přesné polohy jednotlivých elektráren, historické trasy potrubí, výše zásob, náklady, smlouvy, zdroje financování, poruchovost i sociální dopady jsou modelové odhady. Schéma sítě pracuje s regionálními přípojkami a společnou národní bilancí. Trasy na mapě spojují obchodní partnery. Časové řady uchovávají nejvýše 60 uzavřených měsíců.

## Kontroly

`EnergySystemTests` ověřují dvě běžné uzávěrky včetně přenosu účtů přes JSON, zásilek na cestě, návaznosti zásob, cenové identity a rozdělení mezi nástupnické státy. Oddělený běh 600 měsíců používá stejné počáteční obyvatelstvo a příjmy, průchozí přístavy a běžný vývoj energetických účtů. V prvním roce kontroluje odchylku výroby do 5 % od katalogu. Po 5, 10, 25 a 50 letech kontroluje fyzické bilance a pokrytí čisté poptávky. Tento zátěžový test neurčuje vývoj celé ekonomiky.

V kontrolním běhu s výchozím seedem vyrobily země za první rok přibližně 15 107 TWh, tedy o 0,75 % méně než součet katalogu. Tabulka uvádí vždy poslední měsíc období. Podíl pokrytí váží země jejich poptávkou, takže může zakrýt velké místní výpadky.

| Uplynulé roky | Pokrytí poptávky po elektřině | Země s výpadkem přes 15 % poptávky | Podíl jádra a obnovitelných zdrojů |
| ---: | ---: | ---: | ---: |
| 1 | 97,47 % | 11 | 35,7 % |
| 5 | 99,82 % | 2 | 36,5 % |
| 10 | 99,99 % | 0 | 36,6 % |
| 25 | 96,17 % | 25 | 49,2 % |
| 50 | 98,66 % | 10 | 77,3 % |

Výsledky jsou citlivé na odhad věku zdrojů, dostupné přeshraniční přenosy a tempo nahrazování elektráren. Zejména počet regionálních výpadků po 25 letech zůstává nejistý.
