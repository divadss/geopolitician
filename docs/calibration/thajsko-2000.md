# Thajsko a podobné ekonomiky ve World 2000

Kalibrace pokrývá období od ledna 2000 do prosince 2004. Srovnávací běhy před úpravou a po ní používají stejný svět se změnami Bhútánu, Indie a USA, stejný seed 2000 a denní krok se zapnutými událostmi. Pro každou z 12 zemí sledujeme 60 měsíčních uzávěrek. Změny v jedné zemi mohou přes obchod ovlivnit jinou.

## Regionální ekonomika a turistika

[Regionální katalog](../../data/catalogs/regional-markets-2000.json) obsahuje 458 herních regionů Thajska, Malajsie, Indonésie, Filipín, Singapuru, Vietnamu, Kambodže, Laosu, Myanmaru, Srí Lanky a Turecka. Mexiko slouží ke srovnání mimo tento katalog. Zůstává stávající mapa, včetně 77 thajských jednotek. Hranice nemusejí odpovídat dobovému správnímu členění.

- Pro územní rozdíly používáme [Yale G-Econ 4.0](https://gecon.yale.edu/data-and-documentation-g-econ-project), [sešit pro rok 2000 a další období](https://gecon.yale.edu/sites/default/files/files/Gecon40_post_final.xls). V buňkách 1° × 1° příslušného státu počítáme produkt na obyvatele z MER2000_40 a POPGPW_2000_40. V Myanmaru používáme PPP2000_40 kvůli zkreslení oficiálním kurzem. Průměr vážíme průnikem s herním polygonem v souřadnicích mapy. Ze vzorku vylučujeme buňky s nejvýše 200 obyvateli či chybějícím produktem. Dvě filipínské jednotky bez průniku přebírají hodnotu nejbližší buňky.
- Specializace a místní prémie jsou odhady. Násobíme hodnoty podle odvětví koeficientem 0,9 až 1,68 a v TH-20, TH-21 a TH-83 ještě 1,6 kvůli koncentraci podniků a cestovního ruchu. Poměr k populačně váženému průměru umocňujeme na 0,88 (Myanmar 0,55) a omezujeme na 0,35 až 5. Z výsledku odvozujeme podíly národního HDP. Publikované regionální účty mají přednost, což chrání zejména Turecko. Rozdělení práce zachovává počty ekonomicky aktivních a zaměstnaných. Mzdy a volná místa ovlivňují skutečné stěhování.
- Základem příjezdů je [národní katalog](../../data/catalogs/exposure-2000.json). Výchozí váhy destinací jsou odhady, například Bangkok 37 %, Phuket 14 % a Chonburi 12 %. Zbytek po hlavních cílech rozdělujeme podle populace umocněné na 0,76. Počty lůžek vycházejí z 0,003 lůžka na obyvatele a 135 využitých nocí ročně na lůžko zahraniční poptávky. Technické minimum 30 lůžek může u velmi malých ostrovů nadhodnotit kapacitu, zejména u filipínského regionu PGA se čtyřmi obyvateli a nulovým výchozím počtem návštěv. Délka pobytu, sezónnost a intenzita cest jsou modelové. Pobřeží Andamanského moře a Thajského zálivu mají různé sezóny. Domácí klientela má samostatnou cenu. Kapacita, dosažitelnost a rozpočet omezují skutečně zaplacené cesty.

## Zemědělství, měny a elektřina

- Hlavní sklizeň připadá na severu Thajska na říjen, ve středu na listopad a na jihu na únor. Měsíce dalších sklizní i zavlažovaná plocha jsou aproximace. V intenzivně zavlažovaných oblastech Thajska a Vietnamu se sezónní část roční sklizně dělí v poměru 50 %, 31 % a 19 %. Jinde je podíl druhé sklizně 11 % plus 47 % podílu závlah. Zachováváme jedinou bilanci potravin a průběžnou část produkce. Sezónní odchylky dešťů sdílí více států. Počáteční zásoby překlenou období před sklizní.
- Ringgit drží od začátku scénáře kurz 3,80 MYR/USD. Přechod na řízený kurz je zaokrouhlen na červenec 2005. Thajsko, Vietnam a Singapur tlumí tržní pohyb měn rozdílně. Jde o aproximaci odlišných měnových režimů včetně singapurského koše. Síla reakce, limity měsíční změny a intervence jsou odhady. Prodeje deviz omezuje zásoba, nákupy dostupné příjmy. Rezervy zůstávají součástí platební bilance.
- [Makroekonomické profily](../../data/catalogs/emerging-2000.json) doplňují průmyslovou spotřebu, připojování obyvatel a hodnotu výroby v účtech. Elektřina přerozděluje již účtovanou přidanou hodnotu. Rychlost připojování klesá s nasycením a závisí na investicích. Odhad rozestavěných tepelných a vodních zdrojů činí nejvýše 28 % dané existující kapacity. Počáteční rozpracovanost 67 % vyžaduje dofinancovat zbývající práce. Připojení k síti nezaručuje dostupnost proudu v každém měsíci.

## Politika a zdraví

- Podle IPU zůstává na začátku [393 mandátů z voleb 1996](https://data.ipu.org/election-summary/HTML/2311_96.htm). Thai Rak Thai vstupuje do soutěže bez mandátů. Počáteční podpora 31 % je scénářový předpoklad. Od [voleb 6. ledna 2001](https://data.ipu.org/election-summary/HTML/2311_01.htm) model odděluje 400 obvodových míst a 100 míst z celostátních kandidátek s pětiprocentním prahem. Výsledek vzniká podle politické podpory ve hře. Obvody se agregují do regionů, pozdější změny ústavy se zde nemodelují.
- Naděje dožití používá výchozí hodnotu a krátkodobý trend WDI. Nadále reaguje na zdravotní kapacity, nedostatek potravin, nemoci a škody. U Srí Lanky nahrazuje odhad trendu +0,09 roku ročně jednorázový historický propad roku 2004. Simulace nevynucuje historické katastrofy.
- Thajské rozšíření pojištění začíná v dubnu 2001. Odhad základního pokrytí kolem 67 % upravujeme podle urbanizace. Za 18 měsíců může při dostatku financí dosáhnout až 97 %. Venkov dohání větší počáteční rozdíl. Posílení personálu a financované kapacity využívá volné prostředky služeb. Detail zdravotnictví ukazuje aktuální podíl pojištěných odděleně od uskutečněné péče. Parametry reformy jsou modelové předpoklady. Ještě vyžadují ověření proti údajům za jednotlivé provincie.

## Ověření

Srovnáváme [World Development Indicators](https://databank.worldbank.org/source/world-development-indicators) pro reálný a nominální HDP (NY.GDP.MKTP.KD, NY.GDP.MKTP.CD), zaměstnanost (SL.UEM.TOTL.ZS), obyvatelstvo (SP.POP.TOTL, SP.URB.TOTL.IN.ZS, SP.DYN.LE00.IN), zahraniční účty (NE.IMP.GNFS.CD, NE.EXP.GNFS.CD, FI.RES.XGLD.CD, PA.NUS.FCRF), příjezdy (ST.INT.ARVL) a přístup k elektřině (EG.ELC.ACCS.ZS). Výroba v TWh vychází z [Our World in Data](https://github.com/owid/energy-data/blob/master/owid-energy-data.csv).

[Výsledky všech 12 zemí za rok 2004](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/thajsko-2004.csv) obsahují původní běh, nový běh a dostupné historické reference. Růst je změna součtu měsíčních reálných výstupů mezi roky 2000 a 2004. Populaci porovnáváme v polovině roku, rezervy na jeho konci. Pro nezaměstnanost, urbanizaci, kurz, dožití a přístup k elektřině používáme průměr dvanácti měsíců. Příjezdy WDI mohou podle země zahrnovat i jednodenní cesty.

| Thajsko v roce 2004 | Původní běh | Nový běh | Historie |
|---|---:|---:|---:|
| Růst reálného HDP od roku 2000 | 31,91 % | 26,26 % | 25,10 % |
| Obyvatelstvo v milionech | 65,80 | 65,80 | 65,45 |
| Nezaměstnanost | 2,56 % | 2,95 % | 1,51 % |
| Podíl městského obyvatelstva | 34,71 % | 36,72 % | 36,79 % |
| Naděje dožití v letech | 66,93 | 71,64 | 72,10 |
| Devizové rezervy bez zlata v mld. USD | 34,97 | 45,54 | 48,66 |
| Bahtů za USD | 30,27 | 38,49 | 40,22 |
| Výroba elektřiny v TWh | 109,43 | 128,06 | 124,13 |
| Přístup k elektřině | 83,79 % | 93,01 % | 92,20 % |
| Zahraniční cesty s přenocováním v milionech | 6,52 | 10,73 | 11,74 |

V prosinci 2004 mělo všech 77 thajských regionů zahraniční turistické tržby. Pokrytí pojištěním se pohybovalo mezi 94,9 % a 97 %. Ve 14 regionech se uplatnila třetí sklizeň. Podíl nejsilnějšího měsíce na národní sklizni klesl ze 100 % na 31,2 %. Počet vnitrostátních přesunů za rok vzrostl z 65 tisíc na 695 tisíc. Měříme uskutečněné přesuny, jedna osoba se může stěhovat opakovaně.

Ve 12 zemích se průměrná absolutní odchylka růstu reálného HDP snížila z 8,83 na 5,29 procentního bodu. U výroby elektřiny klesla z 9,87 na 5,09 TWh. U nezaměstnanosti naopak vzrostla z 1,39 na 1,41 procentního bodu. Na Filipínách zůstává nepokryto 9,18 % poptávky po elektřině a růst Myanmaru dosahuje 23,34 % oproti referenčním 61,26 %. Kalibrace i vyhodnocení používají stejné období. Pro posouzení přesnosti mimo něj bude nutné ověřit jiné roky a více průběhů událostí.
