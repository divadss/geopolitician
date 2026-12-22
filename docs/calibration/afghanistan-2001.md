# Afghánistán ve World 2000 od října 2001 do října 2002

Tento záznam zachycuje původní verzi simulace. [Opakování po zapojení místní správy](overseas-politics.md) používá stejné zadání a rozšířený výpis.

**Ani v jednom ze tří běhů nedošlo k pádu vlády Tálibánu.** Simulace zachytila pokračující střety, ale ještě 7. října 2002 vedla jako afghánského vůdce Muhammada Umara. Stejný výsledek měly tři kontrolní běhy bez vynuceného konfliktu.

## Srovnání s historií

| Datum | Historický vývoj | Výsledek ve hře |
| --- | --- | --- |
| 7. 10. 2001 | USA se spojenci včetně Británie zahájily operaci proti al-Káidě a Tálibánu. [NATO](https://nato.int/en/what-we-do/operations-and-missions/nato-and-afghanistan), [britská vláda](https://www.gov.uk/guidance/uk-forces-operations-in-afghanistan) | Datum začátku války jsem zadal. Hra v žádném běhu nezaznamenala dalšího člena koalice USA. První střet evidovala o 14 až 18 dní později. |
| 13. 11. 2001 | Tálibán opustil Kábul a kontrolu převzala Severní aliance. [NATO, časová osa na s. 20](https://www.nato.int/nato_static_fl2014/assets/pdf/2020/1/pdf/2019-nato-encyclopedia-eng.pdf#page=20) | Hra neevidovala změnu místní správy ani souběžnou domácí válku. Kód země AFG sám o sobě nerozlišuje afghánské frakce. |
| 5. a 22. 12. 2001 | Bonnská dohoda stanovila předání moci prozatímní správě. Dne 22. prosince se jejího vedení ujal Hámid Karzáí. [Bonnská dohoda](https://www.un.org/womenwatch/afghanistan/documents/2001Dec05_Bonn_agreement.html), [NATO](https://www.nato.int/nato_static_fl2014/assets/pdf/2020/1/pdf/2019-nato-encyclopedia-eng.pdf#page=20) | Ve všech bězích zůstal původní vůdce v prvním funkčním období. |
| Červen až říjen 2002 | V červnu byl Karzáí zvolen do čela přechodného státu. [Zpráva OSN](https://digitallibrary.un.org/nanna/record/533728/files/A_59_370-EN.pdf?registerDownload=1&version=1&withMetadata=0&withWatermark=0#page=10) | Válka mezi stejnými dvěma vládami trvala do konce sledování. V žádném běhu nevznikla přechodná vláda. |

## Co zaznamenala simulace

Součty k 7. 10. 2002 patří celé herní válečné epizodě, tedy oběma stranám dohromady. Vysídlení je údaj z historie konfliktu. Nelze ho přímo porovnat s počtem uprchlíků v zahraničí.

| Náhodné semínko | První střet | Poslední zaznamenaný střet | Úmrtí ve službě | Civilní úmrtí | Vysídlení |
| --- | --- | --- | ---: | ---: | ---: |
| 2000 (výchozí) | 25. 10. 2001 | 7. 10. 2002 | 45 | 0 | 39 048 |
| 2001 | 23. 10. 2001 | 1. 10. 2002 | 44 | 0 | 3 624 |
| 2002 | 21. 10. 2001 | 5. 10. 2002 | 54 | 0 | 3 624 |

Nulový počet civilních úmrtí je další zjevná odchylka. [Human Rights Watch](https://www.hrw.org/news/2003/12/13/afghanistan-us-military-should-investigate-civilian-deaths) uvádí případy z prosince 2001 i července 2002. Hra v těchto třech bězích nezaznamenala žádné použití jaderné zbraně.

## Jak výsledek číst

V [herním katalogu](../../data/catalogs/leadership-2000.json) začíná Afghánistán s vůdcem Mohammed Omar. [Simulace diplomatických krizí](../../src/WorldSim.Simulation/WorldEngine.Opinion.cs) umožňuje otevřít mezistátní válku i bez společné hranice. Ve všech třech případech zůstala vzdálenou kampaní s nulou regionálních bitev. [Historie konfliktu](../../src/WorldSim.Simulation/ConflictEvolution.cs) tak může evidovat střety, zatímco [územní kontrola](../../src/WorldSim.Simulation/TerritorialControl.cs) nedostane žádný místní výsledek ke zpracování.

Historická změna moci v Kábulu byla vnitroafghánská. Test, který sleduje jen americkou okupaci, by ji minul. Proto jsem kontroloval i domácí konflikt, správu Kábulu, jméno vůdce a období vlády. Pro věrohodnější model by bylo potřeba zachytit místní soupeřící politické skupiny, jejich vztah k zahraniční intervenci a možnost předání moci při pokračujícím násilí.

## Opakování

[Skript](../../scripts/afghanistan-audit.cs) načte World 2000 k 1. 1. 2000 a postupuje po dnech do 6. 10. 2001. Pro každé semínko rozdělí stejný stav na dvě větve. Ve větvi `war` nastaví vztah USA k Afghánistánu na −100 a vloží diplomatickou krizi datovanou 2. 10. Běžný krok 7. 10. musí otevřít válku s USA jako iniciátorem. Ve větvi `control` zachová původní stav. Obě větve pokračují do 7. 10. 2002 včetně. Spuštění nemění uložené hry.

```powershell
dotnet run -c Release --file scripts/afghanistan-audit.cs -- 2000
dotnet run -c Release --file scripts/afghanistan-audit.cs -- 2001
dotnet run -c Release --file scripts/afghanistan-audit.cs -- 2002
```

[Výstup CSV](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/afghanistan-2001.csv) obsahuje změny sledovaného stavu, první den každého měsíce a vybraná historická data. Prázdné pole označuje chybějící údaj. Model nedostal jako vstup události 11. září, složení historické koalice ani výsledek bonnských jednání. Test posuzuje následky zadaného začátku války. Tři semínka slouží ke kontrole opakovatelnosti a nestačí k odhadu pravděpodobnosti.
