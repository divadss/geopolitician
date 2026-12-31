# Od diplomatické krize ke koaliční válce

Ve světě World 2000 sledujeme od 1. ledna do 1. dubna 2000 vztahy Ruska a USA. Každý pokus začíná ve stejné pozici. Změny mínění v obou směrech se platí zvlášť. Na začátku má Rusko k USA mínění +4 a USA k Rusku +12. Změna prvního na −100 stojí 10 400 kreditů a změna druhého na −80 dalších 9 200 kreditů.

## Současná pravidla

Pokusy rozlišují, zda vůbec vznikne otevřená válka a zda oslovený spojenec smí vyslat vojsko. Zamítnutí je v přehledu války vidět u konkrétní země s datem a důvodem. Vstup do války ani přímou účast v bitvě si nelze objednat za uvedenou cenu.

| Varianta | Zásahy 1. ledna | Utracené kredity | Co test ověřuje |
|---|---|---:|---|
| `control` | Žádné | 0 | Do 1. dubna nevznikne válka této dvojice. |
| `player` | Pouze mínění Ruska o USA | 10 400 | Krize skončí bez vyhlášení války. |
| `both` | Mínění v obou směrech | 19 600 | Ruské vládě s podporou 40,84 % chybí mandát. |
| `support` | Obě mínění a zvýšení podpory ruské vlády na 45,84 % | 24 600 | Konflikt získá další členy a dojde k přímým bojům. |
| `veto` | Totéž, k tomu mínění Běloruska o USA −99 a podpora běloruské vlády 53,26 % | 43 400 | Bělorusko dostane pozvání, ale nezíská souhlas s nasazením. |
| `cabinets` | Jako `veto`, podpora běloruské vlády 68,26 % | 58 400 | Bělorusko se účastní společného vyhlášení války. |

Ve variantách s pozváním do koalice mění hráč nejprve mínění USA, pak mínění Běloruska a podporu jeho vlády. Následuje podpora ruské vlády a nakonec mínění Ruska o USA. Čísla podpory popisují dvě pozorované situace. O souhlasu rozhoduje i složení parlamentu, instituce a povaha nasazení.

Při zkoušce v prohlížeči 31. prosince 2026 začala válka v posledních třech variantách 6. ledna herního času. První střet nastal 13. ledna. K 1. dubnu se počty zemí lišily i podle toho, zda kronika doložila jejich přímou účast.

| Varianta | Účastníci války včetně Ruska a USA | Z toho v přímých bojích |
|---|---:|---:|
| `support` | 19 | 14 |
| `veto` | 22 | 17 |
| `cabinets` | 23 | 20 |

## Původní měření z 15. prosince 2026

Následující tabulky zachycují dřívější podobu hry před kontrolou důvodu války a mandátu vlády. Pod stejnými názvy variant se tehdy prováděly jiné nákupy.

**Jeden nákup za 10 400 kreditů stačil k rozšíření jedné války na 21 zemí.** V samostatném běhu se podařilo vytvořit koalice na obou stranách. V kontrolním běhu bez nákupu válka Ruska s USA do 1. dubna nevznikla.

### Jeden zásah

V panelu Ruska hráč otevřel **Diplomacie → Bilaterální vztahy**, vyhledal USA, u mínění směrem k partnerovi zvolil **±** a zadal **−100**. Za změnu z +4 zaplatil 104 × 100 kreditů a potvrdil riziko války. Opačný směr měl při otevření +12 a hráč ho neupravoval.

| Datum | Výsledek ve hře |
|---|---|
| 1. ledna | Potvrzený nákup, začátek krize. |
| 6. ledna | Rusko vyhlásilo válku USA. Zatím bez spojenců. |
| 12. ledna | Kronika eviduje první kontakt. |
| 13. ledna | Na stranu USA vstoupilo 19 dalších států. |
| 1. února | Přímou účast má v kronice doloženou původní dvojice. |
| 1. března | Přímou účast má doloženou 20 zemí. |
| 1. dubna | Válka pokračuje, přímou účast má doloženou všech 21 zemí. |

K USA se připojily Austrálie, Belgie, Česko, Dánsko, Filipíny, Francie, Itálie, Jižní Korea, Kanada, Lucembursko, Maďarsko, Německo, Nizozemsko, Norsko, Polsko, Portugalsko, Řecko, Spojené království a Španělsko. [Snímek panelu koalic k 1. dubnu](calibration/coalition-player.png)

### Dvě koalice

Všechny čtyři nákupy proběhly 1. ledna v uvedeném pořadí při výchozím ceníku.

| Panel země | Ukazatel | Změna | Kredity |
|---|---|---:|---:|
| Bělorusko | Mínění o USA | +39 → −99 | 13 800 |
| Bělorusko | Podpora vlády | 48,26 → 53,26 | 5 000 |
| Rusko | Podpora vlády | 40,84 → 45,84 | 5 000 |
| Rusko | Mínění o USA | +4 → −100 | 10 400 |

Rusko a Bělorusko společně vyhlásily válku 6. ledna. Dne 16. ledna vstoupilo na stranu USA dalších 18 zemí. K 1. dubnu bylo rozložení sil **2 proti 19**. Přímou účast hra doložila u 20 zemí. Bělorusko v této době figurovalo jako spolusignatář bez záznamu přímé účasti. [Snímek obou koalic](calibration/coalition-cabinets.png)

### Porovnání dřívějších běhů

| Varianta | Nákupy | Útrata | Členové k 1. dubnu | Doložená přímá účast do 1. dubna |
|---|---|---:|---:|---:|
| `control` | Žádný | 0 | 0 | 0 |
| `player` | Pouze mínění Ruska | 10 400 | 21 | 21 |
| `both` | Mínění Běloruska a Ruska | 24 200 | 19 | 19 |
| `support` | Obě mínění a zvýšení podpory ruské vlády | 29 200 | 18 | 18 |
| `cabinets` | Obě mínění a zvýšení podpory obou vlád | 34 200 | 21 | 20 |

Světový rozsah zde znamená přímou účast zemí z Evropy, Severní Ameriky, Asie a Oceánie ve stejné válce. Hra zobrazuje jednotlivé války a koalice. Součet členů zahrnuje obě hlavní země a jejich spojence s platným členstvím. Přímá účast je kumulativní údaj z kroniky. Příslib pomoci se sám o sobě nepočítá. Ve všech bězích se sleduje pouze válka zahájená Ruskem proti USA. Počty nesčítají různé souběžné války.

Jde o konkrétní průchody hrou. Na výsledku záleží i pořadí nákupů. [Rozhodování o koalicích](../src/WorldSim.Simulation/CoalitionDiplomacy.cs) využívá mimo jiné identifikátor války, který obsahuje revizi světa. Z rozdílu mezi dvěma běhy proto nelze určit samostatný efekt každého nákupu.

## Zopakování v oddělené hře

[Experiment v Playwrightu](../web/tests/coalition-player.mjs) spouští pro každý běh nový server s dočasnou databází. [Příprava účtu](../scripts/coalition-player-account.cs) simuluje předchozí návštěvy hráče, aby mohl utratit naspořené kredity. Za den se připíše běžných 100 kreditů. Pokus `support` tak vyžaduje 246 denních přídělů. Hráč využívá jen panel země a správce ovládá běh času. Skript čte stav přes hráčské API a ověřuje účtenky, zůstatek, identitu války a členství. Výchozí smlouvy, rozhodování vlád i ceník zůstávají beze změny.

Z kořene projektu se sestaveným serverem a webem, po instalaci závislostí Playwrightu a prohlížeče, lze spustit následující příkazy. Při měření byl použit Microsoft Edge s proměnnou `WORLDSIM_BROWSER_CHANNEL=msedge`.

```sh
dotnet build scripts/coalition-player-account.cs -c Release
node web/tests/coalition-player.mjs control
node web/tests/coalition-player.mjs player
node web/tests/coalition-player.mjs both
node web/tests/coalition-player.mjs support
node web/tests/coalition-player.mjs veto
node web/tests/coalition-player.mjs cabinets
```

Záznamy jednotlivých běhů se ukládají do `.local/coalition-RUS-USA-*.json`. Varianty `support`, `veto` a `cabinets` uloží také snímky panelu. Po skončení se testovací server zastaví a jeho databáze se odstraní.
