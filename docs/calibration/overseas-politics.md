# Vzdálená válka a místní správa ve World 2000

**Ve třech bězích s intervencí převzala moc prozatímní vláda 1. ledna 2002.** Ve třech kontrolních bězích zůstal u moci Mohammed Omar. [Původní verze](afghanistan-2001.md) ponechala původní vládu ve všech šesti větvích. Pro srovnání jsou nejdůležitější dvojice ze stejného sestavení hry, protože se mezitím měnily i další části World 2000.

## Afghánistán v běžném kroku hry

[Skript](../../scripts/afghanistan-audit.cs) rozvíjí svět od 1. ledna 2000 po dnech. Dne 6. října 2001 rozdělí každý běh na dvě větve. V první nastaví vztah USA k Afghánistánu na −100 a vloží diplomatickou krizi z 2. října. Další krok musí vyvolat válku 7. října. Druhá větev zachová původní stav. Obě běží do 7. října 2002. Kód nepředepisuje výsledek krize vlády ani datum předání moci.

| Semínko | Podíl Severní aliance v Kábulu 1. 11. | Podíl 1. 12. | Mezistátní mír | Civilní úmrtí | Vysídlení |
| --- | ---: | ---: | --- | ---: | ---: |
| 2000 | 22,74 % | 66,86 % | 15. 6. 2002 | 266 | 49 873 |
| 2001 | 27,47 % | 51,69 % | 25. 5. 2002 | 200 | 10 394 |
| 2002 | 20,82 % | 59,11 % | 4. 5. 2002 | 172 | 8 636 |

V [záznamech po změně](afghanistan-2001-after.csv) jsou úmrtí a vysídlení součty za mezistátní epizodu. Po míru se tento účet uzavře. Další domácí dopady se dál účtují v regionech. Vysídlení neudává počet lidí, kteří k datu pohledu žijí v zahraničí. Velikost ztrát zatím nebyla historicky ověřena.

- **Kábul.** Severní aliance převzala kontrolu 13. listopadu 2001. [Časová osa NATO, s. 20](https://www.nato.int/nato_static_fl2014/assets/pdf/2020/1/pdf/2019-nato-encyclopedia-eng.pdf#page=20) uvádí i předání moci Hámidu Karzáímu. Ve hře první měsíční uzávěrka po 13. listopadu zaznamenala nadpoloviční podíl opozice ve všech třech případech. Přesný den změny uvnitř měsíce z toho určit nelze.
- **Vláda.** [Bonnská dohoda, část I, bod 1](https://peacemaker.un.org/sites/default/files/document/files/2022/07/afbonnagreementenglish2001.pdf#page=2) stanovila předání moci na 22. prosince 2001. Hra předala moc o deset dní později a vygenerovala jméno Abdul Latif Rahmani. Od té chvíle sloupec `opposition` označuje Tálibán. Změna stran vysvětluje i skok v `kabulOpposition`.
- **Pokračování konfliktu.** Při podpisu míru trvala ve dvou bězích občanská válka a ve třetím povstání. K 7. říjnu 2002 všechny tři běhy vykazovaly obnovu. Ve dvou z nich přitom měla opozice v Kábulu stále většinu. Fáze celé země závisí na všech 34 regionech. Samotná obnova ještě neznamená uzavření domácího konfliktu.
- **Omezení.** V žádném běhu se k USA automaticky nepřipojila historická koalice. Zůstalo nula regionálních bitev a suverenita Kábulu se nezměnila. Sloupce `regionalBattles` a `domesticWars` počítají samostatné vojenské záznamy. Místní politický vývoj zachycují `civilPhase`, `viability` a regionální podíly. Tři dvojice běhů nestačí k odhadu pravděpodobnosti ani k ověření dlouhodobého vývoje.

## Vstupy a pravidla

[Zpráva OSN S/2008/695, s. 2](https://documents.un.org/api/symbol/access?l=en&s=S%2F2008%2F695&t=pdf#page=2) poskytuje historický kontext soupeření Tálibánu a Severní aliance. Pro úvodní vládu Tálibánu používá hra **odhad** 10 % místní správy pro opozici ve všech regionech a index uznání 12 ze 100. Územní podíl v celé zemi není měřením místní správy v jednotlivých provinciích. Ostatní země používají existující domácí opozici, případně obecnou regionální opozici. Výchozí index uznání je pak 50 nebo 75. Tyto hodnoty i následující prahy jsou herní předpoklady.

[Denní účtování](../../src/WorldSim.Simulation/ConflictImpacts.cs) po potvrzeném střetu mimo moře se zapojením dotčené země přiřazuje zátěž všem jejím regionům. Tato aproximace vychází z nedostatku místních údajů. Zpočátku činí 0,12 dne, následně závisí na intenzitě a správě. Z více souběžných zásahů se počítá nejvyšší denní zátěž. Služby, zdraví, pohyb obyvatel a obnova používají stávající účty.

[Měsíční uzávěrka](../../src/WorldSim.Simulation/WorldEngine.CivilConflicts.cs) sleduje podíly vlády, opozice a zahraniční správy se součtem 100 %. Zahraniční správa přebírá 100 % při evidované okupaci nebo cizí administraci regionu. Domácí změna vlády zachovává tento podíl i státní hranice. Souhrny používají počáteční počty obyvatel regionů.

[Pravidla přechodu](../../src/WorldSim.Core/CivilConflict.cs) váží kontrolu 25 %, správu 20 %, loajalitu, podporu a finance po 15 % a uznání 10 %. Dva měsíce životaschopnosti pod 46 při vládním podílu pod 70 % umožňují předání vlády, pokud opozice dosáhne 45 % a životaschopnost klesne pod hranici 40 ± 5. Návrat původního hnutí vyžaduje mír, nejméně šest měsíců od předání, tři měsíce krize a alespoň 75 % pro opozici. Šest klidných poválečných uzávěrek s intenzitou pod 15 a vládním podílem nad 65 % uzavře konflikt.

Při uzavření konfliktu se prozatímní vedení v samostatném národním úřadu změní na civilní správu. Držitel úřadu a jeho funkční období zůstanou stejní. U volených úřadů se o řádném nástupnictví rozhoduje podle jejich vlastních pravidel. [Integrační test](../../tests/WorldSim.Tests/WorldIntegrationTests.CivilConflict.cs) kontroluje stav i při další měsíční uzávěrce.

## Šest samostatných zkoušek politických pravidel

[Zkušební skript](../../scripts/civil-transition-audit.cs) volá stejné funkce `Review` a `Settle` jako hra. Každý profil používá osm umělých regionů a 100 semínek od 0 do 99. Po zadaném počtu měsíců zahraničního tlaku sleduje ještě nejvýše 36 měsíců. Výchozí ukazatele, tlak, jeho trvání a rozsah náhodných změn jsou odhady. Těchto [600 výsledků](civil-transition.csv) měří citlivost pravidel. Plný svět včetně ekonomiky a diplomacie byl spuštěn jen pro afghánský pilot výše.

| Profil a historický kontext | Měsíce tlaku | Předání | Povstání | Občanská válka | Návrat hnutí | Uklidnění |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| [Afghánistán 2001, prozatímní správa](https://www.un.org/womenwatch/afghanistan/documents/2001Dec05_Bonn_agreement.html) | 6 | 100 | 52 | 100 | 0 | 100 |
| [Irák 2003, povstání](https://www.iwm.org.uk/sites/default/files/files/2023-01/Press%20Release_2023%20at%20Imperial%20War%20Museums_FINAL.pdf#page=2) | 5 | 100 | 95 | 100 | 3 | 59 |
| [Kosovo 1999, správa OSN](https://www.un.org/en/ccoi/unmik-kosovo) | 3 | 0 | 0 | 0 | 0 | 100 |
| [Libye 2011, pozdější rozdělení země](https://libya.un.org/sites/default/files/2023-06/WHO%20Country%20results%202022.pdf#page=10) | 8 | 100 | 18 | 100 | 88 | 41 |
| [Falklandy 1982, krátký konflikt](https://memorials.iwm.org.uk/memorial/60559) | 3 | 0 | 0 | 0 | 0 | 100 |
| [Vietnam, dohoda v roce 1973 a pád Saigonu v roce 1975](https://history.state.gov/historicaldocuments/frus1969-76v10/pressrelease) | 96 | 100 | 57 | 100 | 100 | 100 |

Sloupce počítají běhy, ve kterých daný stav alespoň jednou nastal. Jeden běh může projít více stavy. Výsledek předání vlády je v každém profilu stejný pro všechna semínka. Zadané počáteční podmínky mají v tomto rozsahu větší vliv než náhodné odchylky. Afghánský profil se vždy uklidní do konce sledování. V libyjském a vietnamském profilu se příliš často vrací původní hnutí. Kosovský profil sám nevytvoří mezinárodní mandát. K historické kalibraci těchto jevů ještě chybějí místní údaje o správě, institucích a proměnách koalic.

## Opakování z kořene repozitáře

```powershell
dotnet run -c Release --file scripts/afghanistan-audit.cs -- 2000
dotnet run -c Release --file scripts/afghanistan-audit.cs -- 2001
dotnet run -c Release --file scripts/afghanistan-audit.cs -- 2002
dotnet run -c Release --file scripts/civil-transition-audit.cs
```

Každý příkaz vypisuje CSV s vlastní hlavičkou. Pro společný soubor ponechte jen první hlavičku ze tří afghánských výpisů. Původní [CSV před změnou](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/afghanistan-2001.csv) zachovává tehdejší rozsah měření.
