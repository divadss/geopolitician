# Dalších 65 návrhů pro World 2000

[Pravidla a původních deset možností](STATEHOOD.md) · [Kódy území a parametry](../src/WorldSim.Simulation/WorldEngine.Initiatives.cs) · [Mapa roku 2000](../data/scenarios/00-world.json)

Scénáře vycházejí ze schváleného seznamu hypotetických změn. Třída A označuje případy s oporou v existující samosprávě, oddělené správě nebo hlasování o statusu. B vyžaduje vzácnou politickou shodu, C výjimečný vývoj. Základ v bodech vstupuje do výpočtu podpory. Sloupec „Jednání“ udává šanci za rok **až po splnění všech podmínek**. O výsledku hlasování a převzetí správy se rozhoduje v dalších letech. Jde o herní odhady pro alternativní vývoj od roku 2000. Územní rozsah nevyjadřuje stanovisko k právním nárokům.

| # | Návrh | ID | Dotčené země | Třída | Základ | Jednání | Podmínka |
| ---: | --- | --- | --- | --- | ---: | ---: | --- |
| 1 | Skotsko | SCO | GBR | A | 43 | 9 % | Mandate |
| 2 | Wales | WLS | GBR | B | 25 | 1,8 % | Services |
| 3 | Cornwall | CRN | GBR | C | 14 | 0,04 % | Crisis |
| 4 | Grónsko | XGL | DNK | A | 53 | 0,9 % | Revenue |
| 5 | Faerské ostrovy | XFO | DNK | A | 45 | 8 % | Revenue |
| 6 | Ålandy | XAL | FIN | C | 19 | 0,04 % | Autonomy |
| 7 | Galicie | GAL | ESP | B | 23 | 1,1 % | Fiscal |
| 8 | Kanárské ostrovy | CNY | ESP | B | 21 | 0,8 % | Districts |
| 9 | Baleáry | BLX | ESP | C | 15 | 0,06 % | Fiscal |
| 10 | Bretaň | BRT | FRA | B | 20 | 0,9 % | Autonomy |
| 11 | Valonsko | WAL | BEL | B | 32 | 3,5 % | Partition |
| 12 | Brusel jako městský stát | BRU | BEL | C | 26 | 0,1 % | Partition |
| 13 | Bavorsko | BAV | DEU | C | 17 | 0,06 % | Crisis |
| 14 | Benátsko | VNT | ITA | B | 29 | 2,2 % | Fiscal |
| 15 | Sardinie | SRD | ITA | B | 28 | 1,8 % | Fiscal |
| 16 | Sicílie | SIC | ITA | B | 25 | 1,2 % | Services |
| 17 | Azory | AZO | PRT | B | 22 | 1,2 % | Revenue |
| 18 | Madeira | MAD | PRT | B | 24 | 1,4 % | Revenue |
| 19 | Vojvodina | VOJ | SRB | B | 28 | 1,2 % | Autonomy |
| 20 | Abcházie | ABK | GEO | A | 62 | 7 % | Recognition |
| 21 | Čečensko | CHC | RUS | B | 44 | 2,8 % | Crisis |
| 22 | Tatarstán | TAT | RUS | B | 32 | 1,6 % | Autonomy |
| 23 | Baškortostán | BSH | RUS | B | 27 | 0,9 % | Crisis |
| 24 | Sacha (Jakutsko) | SAK | RUS | B | 27 | 1,1 % | Supply |
| 25 | Kaliningradská oblast | KLG | RUS | C | 19 | 0,07 % | Supply |
| 26 | Sin-ťiang | XIN | CHN | C | 34 | 0,1 % | Crisis |
| 27 | Hongkong | XHK | CHN | C | 24 | 0,06 % | Opening |
| 28 | Západní Papua | WPA | IDN | B | 41 | 3 % | Mandate |
| 29 | Sabah | SBH | MYS | B | 28 | 1,8 % | Fiscal |
| 30 | Sarawak | SRW | MYS | B | 31 | 1,8 % | Autonomy |
| 31 | Balúčistán | BAL | PAK | B | 35 | 2,1 % | Crisis |
| 32 | Sindh | SND | PAK | C | 19 | 0,06 % | Crisis |
| 33 | Nágáland | NAG | IND | B | 37 | 1,9 % | Mandate |
| 34 | Ásám | ASS | IND | C | 21 | 0,07 % | Crisis |
| 35 | Šanský stát | XSH | MMR | B | 32 | 1,8 % | Autonomy |
| 36 | Kačjinský stát | KAC | MMR | B | 35 | 2,1 % | Fiscal |
| 37 | Bougainville | BOU | PNG | A | 86 | od roku 2019 | [Poradní referendum a ratifikace](calibration/world-territories.md) |
| 38 | Nová Kaledonie | XNC | FRA | A | 41 | 11 % | Mandate |
| 39 | Francouzská Polynésie | XPF | FRA | B | 33 | 2,7 % | Revenue |
| 40 | Západní Austrálie | WAU | AUS | C | 17 | 0,05 % | Crisis |
| 41 | Somaliland | SML | SOM | A | 68 | 6,5 % | Recognition |
| 42 | Zanzibar | ZAN | TZA | B | 32 | 2,4 % | Districts |
| 43 | Cabinda | CAB | AGO | B | 36 | 1,8 % | Fiscal |
| 44 | Katanga | KAT | COD | B | 29 | 1,4 % | Crisis |
| 45 | Biafra | BIA | NGA | B | 33 | 1,8 % | Districts |
| 46 | Ambazonie | AMB | CMR | B | 29 | 2,1 % | Autonomy |
| 47 | Portoriko | XPR | USA | A | 10 | 6,5 % | Status |
| 48 | Havaj | HAW | USA | C | 15 | 0,04 % | Crisis |
| 49 | Alberta | ABT | CAN | C | 18 | 0,08 % | Fiscal |
| 50 | Jižní Brazílie | SBR | BRA | C | 15 | 0,04 % | Districts |
| 51 | Sjednocené Irsko | UIR | GBR IRL | A | 43 | 7,5 % | Transfer |
| 52 | Rumunsko a Moldavsko | ROM | ROU MDA | B | 34 | 1,8 % | Treaty |
| 53 | Sjednocená Korea | UKO | KOR PRK | B | 40 | 1 % | Treaty |
| 54 | Albánie a Kosovo | ALK | ALB KOS | C | 37 | 0,15 % | Treaty |
| 55 | Severská federace | NDF | DNK NOR SWE FIN ISL | C | 23 | 0,08 % | Treaty |
| 56 | Federace Beneluxu | BNX | BEL NLD LUX | C | 24 | 0,1 % | Treaty |
| 57 | Baltská federace | BTF | EST LVA LTU | C | 23 | 0,09 % | Treaty |
| 58 | Iberská federace | IBF | ESP PRT | C | 22 | 0,07 % | Treaty |
| 59 | Východoafrická federace | EAF | KEN UGA TZA | B | 36 | 2,6 % | Market |
| 60 | Senegambie | SGB | SEN GMB | B | 30 | 1,2 % | Treaty |
| 61 | Středoamerická federace | CAM | GTM SLV HND NIC CRI | C | 26 | 0,1 % | Market |
| 62 | Velká Kolumbie | GCO | COL VEN ECU PAN | C | 19 | 0,04 % | Treaty |
| 63 | Austrálie a Nový Zéland | ANZ | AUS NZL | C | 24 | 0,08 % | Treaty |
| 64 | Malajsie a Singapur | MSG | MYS SGP | C | 19 | 0,05 % | Treaty |
| 65 | Východokaribská federace | ECF | VCT GRD LCA DMA | C | 29 | 0,15 % | Treaty |

## Co podmínky měří

- **Mandate** vyžaduje tři po sobě jdoucí roky většinové podpory. U ostatních návrhů stačí dva.
- **Services** vyžaduje decentralizaci alespoň 35 ze 100 a pokrytí služeb alespoň 50 %. Model používá průměr nižší z dostupností zdravotnictví a vzdělání v jednotlivých regionech.
- **Revenue** navíc k pokrytí služeb 50 % vyžaduje výkon na obyvatele alespoň 55 % celostátního průměru. To zastupuje schopnost financovat samosprávu. Hra samostatně nevyčísluje rybolov, konkrétní dotace ani každý místní daňový spor.
- **Crisis** vyžaduje stabilitu pod 40 nebo legitimitu pod 35. **Autonomy** požaduje decentralizaci pod 50 nebo takovou krizi. **Fiscal** vyžaduje deficit nebo alespoň desetiprocentní odchylku výkonu na obyvatele od průměru země.
- **Supply** vyžaduje alespoň 80% pokrytí energetické potřeby ve všech regionech. **Opening** vyžaduje politickou soutěž a mezinárodní otevřenost alespoň 50.
- **Districts** hodnotí každou zapojenou mapovou oblast samostatně. Místní spokojenost upravuje podporu a hlasování pracuje s místní účastí. Veto jediné oblasti zastaví celý návrh.
- **Partition** připouští jednání po osamostatnění Vlámska. Poslední část Belgie vždy zachová právní kontinuitu původního státu.
- **Recognition** přidává po ratifikaci rok pro posouzení mezinárodního uznání. Model předpokládá existenci místní správy. Souhlas nejméně tří dalších států odhaduje z důvěry alespoň 60 vůči vládě, která dohodu podepsala. Jde o zjednodušení diplomacie.
- **Status** rozděluje hlasy mezi nezávislost, přijetí mezi státy USA a zachování statusu. K jednání stačí většina pro změnu v součtu. Žádost o přijetí mezi státy USA eviduje kronika bez změny mezinárodních hranic. V přehledu se ukazuje podpora nezávislosti.
- **Transfer** vyžaduje oddělené většiny v Severním Irsku a Irsku. Vláda Spojeného království musí umožnit hlasování. Po ratifikaci přechází svrchovanost, civilní správa a hospodářská příslušnost osmi oblastí na Irsko. Zbytek Spojeného království zůstává samostatný.
- **Treaty** a **Market** vyžadují souhlas všech členských zemí, občanské svobody, stabilitu a otevřenost alespoň 40. U **Market** musí každý účastník dovážet od dalších členů a rozdíl mezi nejvyšší a nejnižší sazbou daně z příjmů může být nejvýše 15 procentních bodů.

## Omezení mapy a překryvy

Hranice Skotska, Walesu a Severního Irska odpovídají dostupným oblastem mapy. Biafra pokrývá pět jihovýchodních států Nigérie. Ålandy mají v mapě pouze 679 obyvatel, takže jejich ekonomická váha je podhodnocená. Pro Ålandy a Faerské ostrovy místo minima 50 000 obyvatel platí kladná populace, pokrytí služeb alespoň 50 % a běžný test ekonomického výkonu.

V běžném ústavním procesu může země dokončit nejvýše jednu změnu v témže ročním hodnocení. Při rozpadu ústřední vlády může odpadnout několik oblastí současně. V případě souběhu má přednost dřívější položka katalogu. Další federace zahrne jen zbývající území členů. Samostatný stát nepřejímá hlas bývalého správce. Již existující federace brání souběžnému členství v jiné federaci i samostatnému vystoupení regionu.
