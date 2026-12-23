# Délka bojů a nasazení záloh ve World 2000

Navazující měření používá stejná semena jako [předchozí dlouhé běhy](campaign-capacity.md). Párové srovnání zahrnuje pouze semena 100, 110 a 120 na obou stranách. Tři pozorování stačí ke kontrole mechanismu a reprodukovatelnosti. Pro odhad pravděpodobnosti vítězství nebo míru je vzorek příliš malý.

## Rozhodování o míru

- Územní cíl lze považovat za zajištěný teprve po skončení oboustranného odporu na příslušné frontě. Do té doby se postup započítává nejvýše z 80 %. Riziko ztráty území mění ochotu obránce vyjednávat. Záleží na posledním boji v regionu, podpoře vlády, vyčerpání, zátěži hospodářství i délce patové situace.
- Vysoké skóre vyjednavačů samo o sobě nepřepíše nesouhlas hlavních vlád. Zůstává možnost kapitulace, změny cíle, jednání pod tlakem hospodářské nebo vojenské krize a přijetí příměří. Žádné válce není předepsána délka ani výsledek.
- U mezistátní války, která už na začátku probíhá bez určeného iniciátora, se nasazení odvíjí od skutečného kontaktu obou stran, délky bojů a doby klidu. Tlak na pokračování bojů postupně slábne. Hra kvůli tomu nemusí nikomu dodatečně přiřazovat roli útočníka.

## Zásobování a mobilizace

- Přezkum zásobování blokuje další vysílání posil. Při aktivním kontaktu se zásoby dál rozdělují přítomným jednotkám. Odsun při nedostatku zásob vyžaduje průchodnou cestu a uvolňuje přepravní kapacitu postupně. Posádky bez ústupové trasy zůstávají vystavené následkům izolace.
- Pozemní zásobování může vyjít i z povoleného přístavu nebo aktivní základny v cizině. Hostitel musí mít území pod kontrolou. V připravené irácké invazi dostala koalice navíc počáteční povolení k průchodu přes Kuvajt. Proto se v tomto srovnání současně mění logistika i vstup scénáře. Běžná hra toto povolení nepřidává.
- Vycvičení záložníci tvoří samostatné jednotky i při menších počtech. Výběr zázemí zohledňuje obyvatelstvo a vzdálenost k aktivním frontám. Spojení, rozpočet, výstroj a potřebu posil znovu posuzuje plánovač přesunu. U omezeného cíle se velikost sil a nábor odvozují od skutečného rozsahu operace.
- Při doplňování se zachovává rozdíl mezi řádnou službou a zálohou. Ztráty vyřazují odpovídající počet zařazených vojáků z mobilizační evidence. Propuštění do civilu se týká dostupných záložníků doma. Evidence sleduje souhrnné počty. Nedohledává původní jmennou jednotku po návratu z léčení.
- Ochrana dvou soupeřících námořních tras k ostrovu vychází z přepravovaného kontingentu a využitelné hladinové flotily. Při zásahu záleží i na skladbě tříd lodí. Velikost posádek je modelová a výběr tříd uvnitř jednoho střetu probíhá bez opakování.

## Jak číst výsledky

Dnem kontaktu je den s oboustranným pozemním střetem alespoň v jednom sektoru. Počet dní je součtem přes celé okno, nikoli délkou jedné nepřerušené bitvy. Úmrtí vojáků zahrnují všechny složky v účtu zvoleného konfliktu. Datum míru používá hodiny scénáře od 1. ledna 2000. Rok historického profilu mění výchozí vybavení účastníků a období leteckých technologií. Ostatní části světa vycházejí z počátečního stavu hry.

`mobilizedPeak` a `assignedPeak` udávají součty povolaných a vycvičených v jednotkách za všechny účastníky. Část z nich může sloužit jinde. `reserveDeployedPeak` zahrnuje vojáky s rozkazem pro sledované otevřené fronty včetně přesunu. `reserveArrivedPeak` počítá pouze skutečně přítomné, včetně vyloděných a přepravených vzduchem. Jednotlivá maxima mohou nastat v různé dny. `firstArrival` je první den příjezdu od začátku simulace. Chybějící hodnota znamená, že během okna nikdo nedorazil. Vycvičené jednotky mohou zůstat doma, když nenastala potřeba jejich nasazení nebo chyběla dostupná doprava.

## Opakování měření

Po sestavení Release spusťte z kořene repozitáře následující příkazy. Přepínač prostředí `CAMPAIGN_TRACE=1` volitelně zapisuje po dnech na standardní chybový výstup boje, postoje vlád a nasazení záloh.

```sh
cli=src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll
for seed in 100 110 120
do
  dotnet "$cli" campaign-trials data/scenarios/00-world.json all "$seed" 1 0 > "run-$seed.jsonl"
  for trial in horn:952 ukraine:1096 world:90
  do
    dotnet "$cli" campaign-trials data/scenarios/00-world.json "${trial%:*}" "$seed" 1 "${trial#*:}" > "${trial%:*}-$seed.jsonl"
  done
done
python3 scripts/campaign-trials.py run-100.jsonl run-110.jsonl run-120.jsonl --count 3 --step 10 --out docs/calibration/campaign-continuity.csv
```

## Delší sledování

Výsledky níže jsou mediány z plné simulace tří semen. Rozmezí data míru uvádí nejčasnější a nejpozdější podpis. Vrchol příjezdů měří počet mobilizovaných současně přítomných na otevřených frontách.

| Scénář | Okno ve dnech | Dny kontaktu dříve | Dny kontaktu nyní | První příjezd | Vrchol přítomných záložníků | Vojenská úmrtí | Mír v prvním roce |
|---|---:|---:|---:|---:|---:|---:|---|
| Etiopie a Eritrea | 952 | 73 | 237 | 73. den | 21 455 | 16 422 | 4. listopadu až 9. prosince |
| Rusko a Ukrajina | 1 096 | 81 | 234 | 69. den | 150 937 | 54 159 | 26. srpna až 30. září |
| Světová válka | 90 | 53 | 53 | 63. den | 12 801 | 9 008 | Ve všech bězích se dál bojovalo |

U Etiopie a Eritreje vychází mír koncem roku 2000. Srovnání s celkovými ztrátami od roku 1998 by vynechalo předchozí fázi skutečné války. Na Ukrajině probíhají boje déle než v předchozí verzi, ale všechny tři války stále končí v prvním roce. Vstupní svět má jiné územní rozdělení, stav armád i politická východiska. Ani po úpravách tak výsledky nedokládají shodu s víceletou historickou válkou. Ve světové válce bylo při vrcholu bojů v přímém kontaktu 341 728 vojáků na všech frontách dohromady. Většina povolaných nebyla do konce tohoto krátkého okna v poli.

Při kontrole společné výpravy vyšlo najevo, že snížená kvóta pro místní pohraniční akci může před prvním vyloděním vynulovat přidělené síly. Výpočet nyní vyžaduje otevřenou pozemní frontu bez samostatné zámořské kampaně. Při výběru jednotek k nalodění se přeskakují domovské posádky, které po odečtení už odeslaných oddílů nemají dost vojáků pro minimální velikost transportu.

## Krátké běhy a kontrola historických odchylek

[Tabulka deseti scénářů](campaign-continuity.csv) shrnuje závěrečnou sérii na třech semenech. Ukazatel `arrival_runs` udává počet běhů, v nichž záložníci dorazili na frontu. Medián prvního příjezdu zahrnuje jen tyto běhy. Medián vrcholu nasazení zahrnuje i nuly. Při srovnávání konfliktů je podstatné, že výcvik a povolávání vyhodnocuje měsíční uzávěrka. V okně 45 dní proto ještě nemusí první výcvik skončit.

[Samostatná historická kontrola](campaign-continuity-history.csv) zahrnuje také dalších 27 semen pro každý ze tří krátkých konfliktů. Probíhala během ladění přepravy. Výsledky tří společných semen u těchto konfliktů jsou po závěrečné úpravě totožné. Pro reprodukci širší série slouží příkaz níže. Referenční hodnoty jsou z [historických podkladů](ground-reference.csv).

```sh
dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll campaign-trials data/scenarios/00-world.json kargil,falklands,iraq 100 30 0 > history.jsonl
```

| Scénář | Dny kontaktu dříve | Dny kontaktu nyní | Nasazení dříve | Nasazení nyní | Vojenská úmrtí dříve | Vojenská úmrtí nyní | Reference |
|---|---:|---:|---:|---:|---:|---:|---:|
| Kargil | 51 | 51 | 173 654 | 61 517,5 | 1 418,5 | 816 | 1 172 |
| Falklandy | 23 | 23 | 5 273 | 5 273 | 311,5 | 313,5 | 1 001 |
| Irák | 15 | 45 | 81 661 | 154 224,5 | 1 911 | 6 853 | 7 173 |

- Kargil má podobný vrchol přímého boje, z 16 939 na 17 501. Omezení rozsahu operace výrazně zmenšilo zázemí. Odchylka počtu mrtvých se přitom posunula z +21 % na −30 %. Pro další zpřesnění je třeba odlišit efekt dělostřelecké podpory a riziko v horských přístupech.
- Na Falklandách vzrostl medián ztracených lodí z 1 na 1,5. V devíti bězích se nepotopila žádná. Změna velikosti posádek vysvětluje jen část rozdílu. Výsledek stále silně závisí na malém rozsahu vylodění a krátkém souběhu obou zásobovacích tras.
- Irácká fronta byla v kontaktu až do konce 45denního okna ve všech 30 bězích. Jde o dolní mez délky bojů. Měření neprokazuje, že by válka skončila 45. den ani že by se rozpad obrany odehrál stejně jako ve skutečnosti.

## Zámořská kontrola

V doplňkovém scénáři Ruska a Číny proti USA a spojencům se semenem 100 nebyl během prvních 90 dní na frontě žádný záložník. Při prodloužení na 180 dní dorazili první 97. den. V součtu za všechny účastníky dosáhl počet vyslaných vrcholu 39 273 a počet současně přítomných záložníků 18 657. Tyto údaje zahrnují i spojenecké fronty. Nelze je vykládat jako počet vyloděných útočníků. Z celkových 180 dní probíhal oboustranný pozemní boj 143 dní a mír do konce okna nenastal.

```sh
dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll campaign-trials data/scenarios/00-world.json pacific 100 1 180
```
