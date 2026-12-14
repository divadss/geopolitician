# World 2000 – audit všech 198 zemí a správ

14. prosince 2026 · [Výsledky po jednotlivých zemích](audit-zemi-2000.csv) · [Historické podklady](audit-zemi-podklady.csv)

**Přímé opravy se týkají 39 zemí a správ.** Měsíční účetní kontrola prošla pro všech 198 vlád a 3 470 regionů. V obou pětiletých bězích se celkový počet vlád změnil na 199. Tabulka ponechává výchozí kohortu 198 pro srovnání v čase. V 95 řádcích je nejméně jeden signál k prověření včetně chybějících dat. U ostatních zemí je prostor k dalšímu prověření popsán slovně.

Tento dokument zachycuje stav před rozšířením modelu. [Navazující měření](rozsireni-2000.md) používá [doplněné historické reference](overeni-referenci-2000.md).

## Výsledky

| Ukazatel v procentních bodech | Počet zemí | Před úpravou | Po úpravě | Kontrolní běh |
| --- | ---: | ---: | ---: | ---: |
| Průměrná absolutní chyba růstu populace | 193 | 0,600 | 0,348 | 0,345 |
| Medián absolutní chyby růstu populace | 193 | 0,165 | 0,070 | 0,073 |
| Průměrná absolutní chyba růstu reálného HDP | 190 | 10,329 | 10,281 | 10,206 |
| Medián absolutní chyby růstu reálného HDP | 190 | 6,348 | 6,824 | 6,358 |

Počet zemí s chybou populace přes jeden bod klesl z 28 na 16. Největší posun přineslo odstranění opakovaného krácení pozorovaných migračních toků. U reálného HDP zůstalo v hlavním běhu 39 odchylek přes 15 bodů. Průměr se zlepšil nepatrně a medián se zhoršil o 0,48 bodu. U této části zatím nelze tvrdit, že se kalibrace plošně zlepšila.

| Země | Růst populace před | Po | WDI | Růst HDP po | WDI |
| --- | ---: | ---: | ---: | ---: | ---: |
| Saúdská Arábie | 10,39 % | 21,19 % | 21,58 % | 14,01 % | 17,75 % |
| Katar | 14,42 % | 19,51 % | 19,90 % | 23,83 % | 37,70 % |
| Palestina | 14,07 % | 10,12 % | 10,76 % | 14,70 % | 10,33 % |
| Česko | 0,24 % | 0,24 % | −0,57 % | 30,55 % | 13,03 % |
| Etiopie | 12,82 % | 12,81 % | 12,85 % | 15,00 % | 22,16 % |
| Fidži | 4,37 % | 4,10 % | 3,98 % | 9,95 % | 11,95 % |
| USA | 3,97 % | 3,97 % | 3,77 % | 11,41 % | 9,60 % |
| Čína | 2,60 % | 2,55 % | 2,65 % | 43,12 % | 43,51 % |

### Kde pokračovat

1. **Ropné a investiční zlomy.** Rovníková Guinea má růst 78,8 % proti 206,9 %, Čad 20,9 % proti 85,7 %. Prověřit především načasování náběhu kapacit. Přepsání výstupu podle budoucího HDP by skrylo příčinu.
2. **Obnova a krize.** U Bhútánu a Moldavska je kumulovaný růst nižší o více než 40 bodů. Česko naopak roste o 17,5 bodu rychleji. U investic je vhodné rozlišit výstavbu, dokončení a následné využití.
3. **Migrační bilance.** Největší odchylky mají Moldavsko, San Marino, Sierra Leone, Afghánistán a Seychely. U Moldavska se odchylka zhoršila z −4,68 na −5,25 bodu. Prověřit rozdíly ve vymezení rezidentů, revize sčítání a návraty po krizích.
4. **Dostupnost dodávek.** Nejhorší roční nedostatek jídla překročil 1 % ve 13 zemích. Na Filipínách činil 10,1 %. Tamní výpadek elektřiny v prosinci 2004 dosáhl 31,0 %. Ověřit více měsíců, sezónnost a regionální kapacity. Prosincová hodnota sama nepopisuje celý rok.
5. **Veřejné finance.** U 22 vlád překročil dluh 100 % HDP. V Libérii vyšlo 414 %. Pro posouzení je potřeba rozlišit staré závazky, oddlužení a propad jmenovatele.
6. **Politika.** V základním běhu mělo všech 198 výchozích vlád při první a poslední kontrole stejnou kategorii režimu. Pět let není dost na odhad pravděpodobnosti přechodů. U čtyř správ zůstává provizorní zařazení.

## Co bylo kontrolováno

[Výsledky všech 198 zemí a správ](audit-zemi-2000.csv) obsahují jeden řádek na výchozí vládu. [Podklady a komentáře](audit-zemi-podklady.csv) uchovávají hodnoty použité pro srovnání, provedenou opravu i hypotézu k prověření. Prázdné číselné pole znamená chybějící srovnání. Sloupec `change` uvádí jen cílené zásahy. Společná úprava migrace a růstu může ovlivnit i zemi bez takového záznamu. Zjištění sama o sobě nedokládají chybu programu.

- Základ před změnami je revize `584355e`. Běhy od 1. ledna 2000 do 1. ledna 2005 mají 1 827 dnů a 60 měsíčních uzávěrek. Základní semeno událostí je 2000, kontrolní 2001. Druhý běh ověřuje citlivost na události. Ze dvou běhů nelze odvodit četnost vzácných dějů.
- Časové srovnání používá roky 2000 a 2004. U každého se stav obyvatel uprostřed roku odhaduje průměrem počátku a konce roku. Reálný HDP porovnává celoroční výstup v roce 2004 s rokem 2000. Referenci tvoří součin čtyř meziročních růstových faktorů 2001–2004. Tyto čtyři roky HDP slouží jen k ověření. U obyvatelstva a cen simulace čerpá z historických řad, takže shoda částečně měří věrnost přenosu dat.
- Chyba je rozdíl temp v procentních bodech, kladné znaménko označuje nadstřelení. V souhrnu má každá země stejnou váhu. Sloupce s koncovkou `base` jsou původní běh, `sim` opravený, `ref` reference a `alt` druhé semeno. Údaje z února 2000 nevstupují do ročních součtů podruhé.
- Populační bilance v osobách pokrývá celých pět let. Zbytek je změna počtu rezidentů po odečtení narozených a čisté migrace a přičtení zemřelých. Při změně území se může změnit i počet lidí zahrnutých do statistiky. Například u Papuy-Nové Guineje je potřeba posuzovat časovou řadu spolu s územními změnami.
- Nezaměstnanost je doplněk k roční zaměstnanosti v pracovní síle. Dluh je podíl na HDP. Inflace v prosinci 2004 je meziroční, historický průměr za rok 2004 je orientační. Podpora vlády je průměr roku 2004, stabilita je stav na konci roku. Obě skóre mají rozsah 0–100 a vyjadřují stav modelu.
- Jídlo je společná jednotka. Měří se podíl nepokryté poptávky, nejvyšší roční průměr a počet měsíců zásob na konci běhu. Energetické krytí je roční průměr. Neuspokojená poptávka po elektřině je samostatný podíl v prosinci 2004. Jde o výsledek simulace dodávek, který se nedá přímo srovnávat s podílem domácností připojených k síti.
- Filtr `review` zvýrazňuje odchylku růstu populace nad 1 bod, růstu HDP nad 15 bodů, nezaměstnanosti nad 5 bodů, rozdíl růstu HDP mezi semeny nad 5 bodů, nejhorší roční nedostatek jídla nad 1 %, prosincový výpadek elektřiny nad 5 %, závěrečný dluh nad 100 % HDP a populační zbytek nad 0,1 % výchozího počtu. Přidává i chybějící srovnání a neurčené politické profily. Prahy slouží k třídění dalších kontrol. Nejde o cíle pro herní ekonomiku.

## Opravy a jejich původ

### Obyvatelstvo a území

[World Development Indicators](https://databank.worldbank.org/source/world-development-indicators), vydání 11. listopadu 2026, získáno 14. prosince 2026. Data po letech lze stáhnout například přes [API pro počet obyvatel](https://api.worldbank.org/v2/country/all/indicator/SP.POP.TOTL?date=2000:2005&format=json&per_page=2000). Soubor s podklady obsahuje SP.POP.TOTL, NY.GDP.MKTP.KD.ZG, SL.UEM.TOTL.ZS a FP.CPI.TOTL.ZG. Pro vstupy se dále využívají SP.DYN.CBRT.IN, SP.DYN.CDRT.IN a SM.POP.NETM. Soubory a kontrolní součty eviduje `opening-calibration-2000.json`.

- Import nyní rozpozná XKX → KOS, PSE → PSX a SSD → SDS. Časové řady narození, úmrtí a migrace existují pro 193 vlád. U Palestiny se doplnily také domácí spotřeba, tvorba kapitálu, úspory, soukromý úvěr, obiloviny pro souhrnný odhad jídla, ceny a výchozí cyklus.
- Súdán včetně jihu a Jugoslávie včetně Černé Hory používají každý rok sazby vážené obyvatelstvem a součet migračního salda. Kosovo je vedené samostatně. Místní výchozí sazby zůstávají zachovány. U HDP jsou dnešní řady Srbska a Súdánu jen přibližným srovnáním. Totéž platí při odlišném zahrnutí závislých území například u Číny, USA, Británie, Francie, Nizozemska a Dánska.
- Pozorovaná migrace už obsahuje běžný účinek víz. V simulaci se znovu nesnižuje stejnou měrou jako volný obrat. Od míry omezení 0,70 do 0,90 se odhadovaná dostupnost postupně snižuje. Při 0,90 mizí možnost dorovnání přes společnou nabídku. Kapacity bydlení, dostupné osoby, výslovná pravidla vstupu, omezení v krizi a jednotlivé trasy zůstávají závazné. Hranice 0,70 je modelový odhad.
- [WPP 2024 přes Our World in Data](https://ourworldindata.org/grapher/population) nahrazuje odhady rezidentů Cookových ostrovů, Niue, Anguilly, Montserratu, Falkland, Svaté Heleny, Svatého Bartoloměje, Guernsey a Jersey. U posledních dvou se už nepoužívá společný počet obyvatel dvakrát. [Jižní Georgie](https://gov.gs/) nemá stálou populaci a má technické minimum jednoho rezidenta. U [Kiribati](https://nso.gov.ki/census/census-tables-1968-2010/) a Vatikánu zůstává dobový údaj.
- [ÅSUB, tabulka BE04](https://www.asub.ax/en/statistics/population/size-and-structure-population) uvádí v roce 2000 na Ålandech 25 776 lidí. Odhad rozlohy souše je 1 553 km². [GHS-POP](https://doi.org/10.2905/2ff68a52-5b5b-4a22-8f40-c41da8332cfe) dává v rozsahu mapy Somalilandu 2 273 348 lidí. Obě oblasti jsou uvnitř národních součtů populace, rozlohy i výkonu.
- Pro sever Kypru se používá zaokrouhlený odhad 226 tisíc mezi [sčítáními 1996 a 2006](https://stat.gov.ct.tr/) a pro [pásmo OSN](https://unficyp.unmissions.org/about-buffer-zone) přibližně 10 tisíc. Celkový počet a rozloha byly sjednoceny s WDI. HDP vládou spravované části je zachován, na severu a v pásmu zůstává odhad výkonu na obyvatele. Výsledný součet nelze přímo srovnat se samotnou vládou spravovanou částí.

### Národní účty a měny

- [UNSD National Accounts Main Aggregates](https://unstats.un.org/unsd/amaapi/api/file/2), rok 2000, běžné USD. Řádky 184 a 412 dávají 99,984 mil. USD pro Cookovy ostrovy a 1 699,721 mil. USD pro Kosovo. U Niue zůstalo 7,6 mil. USD jako odhad. Územní výstup doplněn také pro Anguillu, Britské Panenské ostrovy, Kajmany, Montserrat a Turks a Caicos. HDP skupiny CHI podle WDI rozdělen mezi Guernsey a Jersey podle počtu obyvatel. [WEO, hrubý veřejný dluh](https://www.imf.org/external/datamapper/GGXWDG_NGDP@WEO) z výchozího katalogu dává Austrálii 19,5 % a Tchaj-wanu 26,2 % HDP.
- Historický profil přepočítá z výchozích účetních jednotek produkci regionů i dluh. [WDI PA.NUS.FCRF](https://data.worldbank.org/indicator/PA.NUS.FCRF) udává roční kurzy za USD. Jde o 0,660931 GBP, 8,755 SVC, 63,1659 YUM jako aproximaci pro Jugoslávii, 4 474,15375 AZM po přepočtu 1 ku 5 000 a 1 322,4905 SRG po přepočtu 1 ku 1 000. Kosovo používá účetní marku při [1,95583 DEM za euro](https://eur-lex.europa.eu/eli/reg/1998/2866/oj/eng). Ekvádor používá 25 000 ECS za USD jako dobový přechodový kurz při dolarizaci. V Somálsku je 9 571,5 SOS za USD implicitní poměr NY.GDP.MKTP.CN a NY.GDP.MKTP.CD. Tyto převody nejsou denní tržní kotace k 1. lednu.
- U Angoly, Běloruska a DR Kongo se šest ročních hodnot inflace nad 100 % zachovalo na horní hranici vstupu. Složka cenového indexu založená na historii nadále používá pásmo −15 % až +20 % ročně. Ve sloupcích `cpi00` až `cpi04` jsou původní pozorované sazby.
- Prostor pro dodatečný růst produktivity z investic se při silném oživení zmenšuje podle stejného tempa jako růstová motivace. Jde o odhad. Model dále počítá s omezením podle investic, produktivity, obyvatel a dostupných vstupů.

### Politická data

Kde řada V-Dem chyběla, použil jsem jako herní odhad volební demokracie doložené volby a složení komor v `competitive-calendars.json`, `assemblies-2000.json` a `assemblies-2000-supplement.json`. Sedmnáct dotčených malých států je vyznačeno ve sloupci oprav. Jde o odvozenou klasifikaci. Podkladové záznamy obsahují odkazy na jednotlivé volby, například [Kiribati](https://data.ipu.org/election-summary/HTML/2169_02.htm) a [Tuvalu](https://data.ipu.org/election-summary/HTML/2327_02.htm).

Brunej je při startu absolutní monarchie, Vatikán teokracie. U Kosova se vyhodnocuje skutečné ID scénáře a prozatímní správa. U Mikronésie, Monaka, Tongy a Palestiny zůstává obecný politický profil. Prostá změna kategorie by zde mohla vytvořit neověřený volební kalendář nebo pravomoci vlády.

## Opakování kontroly

Výpočetní skripty se spouštějí z kořene repozitáře. Při obnově dat se po přípravě regionů spustí `node scripts/reconcile-opening-areas.mjs`, následně `m3-coverage data/scenarios/00-world.json web/public --refresh-comparisons`. Pro běžnou kontrolu přepínač pro přepis katalogů vynechte. Přípravu výchozích řad popisuje [DATA.md](../DATA.md). Každý běh potřebuje vlastní sestavení a scénář dané revize.

```bash
dotnet build -c Release
cli=src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll
world=data/scenarios/00-world.json
# Na revizi 584355e vytvořte stejným příkazem se semenem 2000 soubor pred.json.
dotnet "$cli" audit-all "$world" 1827 2000 > po.json
dotnet "$cli" audit-all "$world" 1827 2001 > kontrola.json
python3 scripts/audit-countries.py pred.json po.json kontrola.json
```

Porovnání vyžaduje všech 198 kódů v každém vzorku, správné kalendářní období a úspěšné účetní kontroly. Kontrola nepokrývá každý možný průběh hry. Historické hranice, část vlajek, místní dopravní kapacity a přesné institucionální uspořádání zůstávají místy rekonstruované.
