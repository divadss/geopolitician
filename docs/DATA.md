# Data sources and coverage

| Dataset | Coverage | Status |
| --- | --- | --- |
| Earth governments | 195 baseline country profiles and five separate territorial administrations derived from 258 Natural Earth units | Modern reference geography with year-2000 administrative assignments |
| Earth subdivisions | 3,470 regional polygons, including compact game regions and overseas and autonomous regions | Modern reference geometry |
| Earth surface | Global shaded relief, 500 rivers and coarse lakes | Modern reference geometry |
| National year-2000 statistics | Population, land area, GDP, labor, purchasing power, satisfaction, public services, taxes, debt and monetary rates | Historical observations and documented estimates |
| Earth calibration | 200 government economies and 3,470 modeled regions | Historical national anchors and modeled allocations |
| Earth flags | Local symbols for mapped territories with matching ISO flag assets | Modern cartographic reference assets |
| Earth transport infrastructure | 9 ports, 8 airports, 3 rail sites and 2 canals | Verified reference sites for 2000 |
| Laboratory fixture | Three fictional countries, six regions, two currencies, staple trade, tourism and Lydia service profiles | Isolated test data |
| Civil terminal fixture | Eight fictional ports and airports | Test-only capacity and disruption inputs |
| Event catalog | 60 supplied definitions in schema 2 | Validated input; illustrative probabilities |
| Reference scenarios | 11 supplied examples in schema 1 | Isolated test data |
| Interventions | Six proposed entries in schema 1 | Inactive source data |

The atlas covers modern administrative geometry. Some borders, territory labels, capital locations and shapes differ from January 2000. The simulation advances the baseline countries and separately modeled territorial administrations. The map and territory picker also open five unpopulated or treaty-governed geographic areas. Czechia’s original regional example remains in the scenario. Germany and Norway now have first-level regions, and the historical energy disruption originates in the Norwegian model region of Rogaland.

- The 1:10m ADM0 and ADM1 inputs come from Natural Earth v5.1.1. Region polygons were cleaned and simplified together, then dissolved by country to produce the outer borders. Seven ADM0 polygons supply units absent from ADM1. Country and subdivision layers share their exterior edges. Czech subdivision identifiers are mapped to the existing ISO codes used by the simulation. Lakes use Natural Earth v5.1.2 at 1:110m. [Natural Earth cultural vectors](https://www.naturalearthdata.com/downloads/10m-cultural-vectors/) · [Terms of use](https://www.naturalearthdata.com/about/terms-of-use/)
- Country observations use World Bank indicators SP.POP.TOTL, AG.LND.TOTL.K2 and NY.GDP.MKTP.CD for 2000. GDP per capita is annual GDP divided by the recorded population. Null values indicate an unavailable observation. These figures are retrospective series using World Bank country definitions. [World Development Indicators](https://databank.worldbank.org/source/world-development-indicators)
- Natural Earth Shaded Relief Basic 1:50m v3.2.0 was downsampled and reprojected to Web Mercator for the bundled display image. [Shaded relief](https://www.naturalearthdata.com/downloads/50m-raster-data/50m-shaded-relief/)
- The local flag sprite combines 4:3 assets from Flag Icons v7.5.0. These describe the map’s modern reference geography. A territory without a matching symbol can appear without a flag. [Flag Icons](https://github.com/lipis/flag-icons/tree/v7.5.0) · [License](https://github.com/lipis/flag-icons/blob/v7.5.0/LICENSE)
- The three supplied Czech-language JSON attachments are preserved verbatim in `data/catalogs` and `data/fixtures`. English scenario definitions live in `data/scenarios`. The proposed intervention catalog is retained for later work.

## Public safety

The worldwide safety model uses four illustrative annual incidence priors per 100,000 residents. These are 2,100 property incidents, 360 violent incidents, 235 fraud incidents and 70 corruption or abuse incidents. The initial reporting and recording shares are 47% and 88%. Case capacity starts from 85 police full-time equivalents and 180 court cases per 100,000 residents, with monthly funding and capacity adjustments. Individual country calibrations can replace these defaults. The initial confidence estimate uses each country's existing opening government-support input. The counts, confidence and sense of safety shown in the observer are simulated national measures. The 12-month map rate uses recorded cases and the modeled national population. Country-level coverage also applies when the user has selected a region. [UNODC guidelines for the production of police statistics](https://www.unodc.org/documents/data-and-analysis/statistics/Statistical_guideline_Police_Forces.pdf)

## Political attribution

### Historical institutional practice

The opening world uses the last complete pre-scenario year, 1999, for four national axes of institutional practice. The data are retrospective V-Dem estimates. The game rescales the published 0–1 indices to 0–100. The opening constitutional rules and the regime categories retain their existing inputs. Country-year values can describe a period that included a change of government or administration. [V-Dem Country-Year Core v16](https://doi.org/10.23696/vdemds26) · [V-Dem codebook](https://v-dem.net/documents/70/codebook_v16.pdf)

| Practice axis | V-Dem input | Governments with evidence |
| --- | --- | ---: |
| Political competition | Electoral democracy index `v2x_polyarchy` | 173 of 200 |
| Executive checks | Mean of `v2x_jucon` and `v2xlg_legcon` | 167 of 200 |
| Civil liberties | Civil liberties index `v2x_civlib` | 173 of 200 |
| Direct participation | Direct popular vote index `v2xdd_dd` | 173 of 200 |

Government codes are matched directly, with V-Dem's `XKX` mapped to the atlas ID `KOS`. The Palestinian profile spans a different territory from the V-Dem West Bank series and uses model defaults. Twenty-seven governments have no matched records. Six more have only one component of executive checks. The model uses its fallback for a missing axis and treats a published zero as valid evidence. The report retains the published endpoints where available and reports the two executive-checks components separately. The game averages their point estimates and does not infer a composite interval. [V-Dem codebook](https://v-dem.net/documents/70/codebook_v16.pdf)

The bundled catalog contains a 1999 extract from Coppedge et al. (2026), *V-Dem Country-Year Dataset v16*, Varieties of Democracy Project. The extract uses the source data's Creative Commons Attribution-ShareAlike 4.0 license. It includes the selected series and published interval endpoints where provided, filtered and matched to the atlas. [Original dataset](https://doi.org/10.23696/vdemds26) · [Dataset license and download](https://www.v-dem.net/data/the-v-dem-dataset/) · [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/)

To reproduce the extract, download the Country-Year Core v16 CSV archive from V-Dem, verify archive SHA-256 `9055455c4adacd1ad9e78f1a7f3ac0768bdf26992e7651c0602a43ca7bdd4506` and extract its CSV. The game loads the compact JSON locally. The CLI reports per-government coverage, loaded values and available uncertainty ranges.

```text
node scripts/prepare-institution-evidence.mjs V-Dem-CY-Core-v16.csv
dotnet run -c Release --project src/WorldSim.Cli -- institution-coverage data/scenarios/00-world.json
```

The first atlas pass groups the 258 source units into 195 baseline countries, 50 dependent regions and 13 territory polygons for review. The country-list convention uses the modern UN membership and permanent observer list. The territorial administration pass uses effective government at the opening date to assign selected polygons and simulation records. [Sovereignty crosswalk](../data/catalogs/sovereignty.json) · [UN members](https://www.un.org/en/about-us/member-states) · [UN observers](https://www.un.org/en/about-us/non-member-states)

| Region | Country profile |
| --- | --- |
| Greenland and Faroe Islands | Denmark |
| Akrotiri and Dhekelia | United Kingdom |
| Northern Cyprus and the UN Buffer Zone | Cyprus |
| Åland | Finland |
| Hong Kong and Macau | China |
| Puerto Rico | United States |

The setup uses Greenland’s position in the Danish Realm and the United Kingdom’s sovereignty over the two base areas under the 1960 treaty. The UN mission supervises the Cyprus buffer zone. [Danish Prime Minister’s Office](https://english.stm.dk/the-prime-ministers-office/the-unity-of-the-realm/greenland/) · [1960 Treaty of Establishment](https://treaties.un.org/doc/Publication/UNTS/Volume%20382/v382.pdf#page=20) · [UNFICYP](https://unficyp.unmissions.org/en/about-buffer-zone)

Each assigned territory is one first-level game region. Its population, production, energy and starting indicators carry over from its source profile. The consolidated economy converts nominal values to the sovereign country’s currency and remaps energy shipments to the new region IDs.

### Territorial administrations

Kosovo opens under the UN Interim Administration Mission, with its own budget and modeled economy. Its provisional Assembly convenes on 10 December 2001 with the 120 seats from the November election. The simulation uses the shared German mark currency record already in the scenario. Opening output and resident population are anchored to the early World Bank assessment. [UNMIK mandate](https://peacekeeping.un.org/en/factsheet/unmik) · [UNMIK inaugural session](https://unmik.unmissions.org/en/press-releases/kosovo-provisional-self-government-formed) · [World Bank economic estimates](https://documents1.worldbank.org/curated/en/209881468766778423/pdf/multi0page.pdf#page=18)

Taiwan opens as a self-governing administration with the New Taiwan dollar, the Legislative Yuan and a separately elected president. The opening assembly and the 2000 presidential ballot use the published election records. The population, national output and exchange-rate anchors use the same calibration as the base world generator. [Legislative Yuan](https://www.ly.gov.tw/EngPages/List.aspx?nodeid=338) · [Taiwan Central Election Commission](https://web.cec.gov.tw/english/article/21788) · [Taiwan national accounts](https://ws.ndc.gov.tw/Download.ashx?icon=..pdf&n=MjAwNS4wM0AyMjYwNjQuNDY5MzU4NTA0NDNALnBkZg%3D%3D&u=LzAwMS9hZG1pbmlzdHJhdG9yLzExL3JlbGZpbGUvNTgxNy83MDc5LzAwMDI4NTNfMy5wZGY%3D)

The Cook Islands and Niue have their own parliaments, executives and fiscal accounts. Both remain in free association with New Zealand and share the New Zealand dollar. Cook Islands output uses the UN's 2000 GDP per capita. Niue's opening population is estimated from the nearby census. [New Zealand Ministry of Foreign Affairs and Trade](https://www.mfat.govt.nz/assets/OIA/OIA-2023/OIA-28505-US-recognition-of-Cook-Islands-and-Niue-30-March-2023.pdf#page=18) · [Cook Islands Parliament](https://parliament.gov.ck/our-people/members/) · [UN national accounts](https://data.un.org/Data.aspx?d=SNAAMA&f=grID%3A101%3BcurrID%3AUSD%3BpcFlag%3A1%3Byr%3A2000) · [Niue Statistics Office](https://niuestatistics.nu/population/population/)

Western Sahara’s separate profile models the Sahrawi administration under the Polisario Front and the 51-seat Sahrawi National Council. The atlas approximates the division along the berm using its existing polygons and assigns the Moroccan-administered areas already in the atlas to Morocco. Opening population and output for the separate profile are estimates for its mapped area. USD is its accounting unit. [MINURSO historical background](https://minurso.unmissions.org/en/background) · [Western Sahara report for 2000](https://2009-2017.state.gov/j/drl/rls/hrrpt/2001/nea/8281.htm) · [Sahrawi Constitution, 1999](https://www.crteducazione.org/wp-content/uploads/2025/03/ESH_Constitution_1999_ES.pdf#page=9)

The Siachen Glacier polygon joins the Jammu and Kashmir model region. Bajo Nuevo Bank and Serranilla Bank join Colombia’s existing San Andrés archipelago region. These geographic attachments use the parent government's accounts and preserve existing model population and production. Antarctica, Bir Tawil, Brazilian Island, the Southern Patagonian Ice Field and Scarborough Shoal remain geographic areas. The opening calibration estimates economic and service values where period observations are missing. [Territorial administration catalog](../data/catalogs/territorial-administrations-2000.json) · [Antarctic Treaty](https://www.ats.aq/e/antarctictreaty.html) · [Siachen historical assessment](https://www.sandia.gov/app/uploads/sites/148/2021/07/sand20075670-2.pdf#page=16) · [ICJ territorial and maritime dispute](https://api.icj-cij.org/sites/default/files/case-related/124/124-20121119-JUD-01-00-EN.pdf#page=42)

## Regional consolidation

Slovenia uses six game regions formed by pairing adjacent statistical regions. Central Slovenia combines Osrednjeslovenska and Zasavska. Northwest Slovenia combines Gorenjska and Goriška. Coast and Karst combines Obalno-kraška and Primorsko-notranjska. Southeast Slovenia combines Jugovzhodna Slovenija and Posavska. Savinja and Carinthia combines Savinjska and Koroška. Drava and Mura combines Podravska and Pomurska. Latvia uses Riga, Pierīga, Kurzeme, Latgale, Vidzeme and Zemgale, the six statistical regions in use before 2024. The [regional crosswalk](../data/catalogs/region-groups.json) assigns the original atlas units using their largest polygon overlap with Eurostat NUTS 2021 boundaries. Each of the resulting groups is checked for shared-edge connectivity. [Statistics Slovenia, SURS](https://stat.si/obcine/en) · [Central Statistical Bureau of Latvia](https://stat.gov.lv/en/statistics-themes/environment/nature-resources/publications-and-infographics/21408-statistical) · [Eurostat GISCO NUTS 2021](https://gisco-services.ec.europa.eu/distribution/v1/nuts-2021.html)

The automatic rule applies to countries with more than six domestic subdivisions, up to 70,000 km² of domestic land and an average subdivision area of at most 1,250 km². The target is six groups, with five up to 10,000 km², four up to 3,000 km² and three up to 200 km². The smallest groups merge first. The algorithm prefers shared borders and uses distance and resulting size to choose a nearby group. Islands and separated areas can join their closest group across water. Each group uses a name from its original areas. Regions with separately calibrated opening values, such as overseas territories, retain their own profiles.

Greater London combines all 32 boroughs and the City of London. The Dominican Republic has five game regions based on its statistical macroregions, with Cibao split into east and west and Ozama retained on its own. Uganda uses Central, Eastern, Northern and Western. Elsewhere, countries with more than six domestic regions can consolidate clusters of at least four subdivisions of up to 750 km² that share edges. Those clusters are divided into groups targeting an average of up to 3,000 km². The crosswalk uses the atlas reference polygons. [Greater London Authority](https://www.london.gov.uk/programmes-strategies/planning/london-plan/the-london-plan-2021-online/annex-3-london-plan-glossary) · [Dominican National Statistics Office](https://www.one.gob.do/media/nu1dnkfi/informe-viviendas-y-hogar-xcnpv-digital.pdf#page=13) · [Uganda Bureau of Statistics](https://www.ubos.org/glossary/?a=r)

The generator uses the same assignment for map polygons and simulation records. It verifies the original exterior edges, sums population and additive economic values, and reroutes energy shipments to the merged regions.

## Rivers

The atlas shows the 500 longest named rivers in the Natural Earth 1:10m source by great-circle length along the mapped centerlines. The generator groups named reaches of major stems such as the Nile and Yangtze. Centerlines through lakes count toward the ranking. The display geometry is simplified and follows river reaches. Five zoom tiers progressively reveal ranks 1–25, 26–90, 91–190, 191–320 and 321–500. [Natural Earth rivers and lake centerlines](https://www.naturalearthdata.com/downloads/10m-physical-vectors/10m-rivers-lake-centerlines/) · [USGS on river length measurement](https://www.usgs.gov/water-science-school/science/rivers-world-worlds-longest-rivers)

Download the [Natural Earth v5.1.2 river GeoJSON](https://raw.githubusercontent.com/nvkelso/natural-earth-vector/v5.1.2/geojson/ne_10m_rivers_lake_centerlines.geojson) and regenerate the river layer from the repository root.

    node scripts/prepare-rivers.mjs <river-source.geojson>

## Historical transport infrastructure

The [transport catalog](../data/catalogs/transport-2000.json) anchors the Earth atlas to 2000. It has 500 airports, 500 ports, 500 rail sites and 96 canals. Each point has a stable ID, category, display name, representative WGS 84 coordinates and repository provenance. Individually sourced anchors include Hamburg at Burchardkai, Singapore at Tanjong Pagar, the Chek Lap Kok airport in Hong Kong and Prague-Ruzyně Airport.

| Category | Selection and historical evidence |
| --- | --- |
| Airports | Scheduled air connections in November 2000 determine the rank. Published period coordinates are paired with airport names and codes from OurAirports. Where an airport later moved, period coordinates and documented names take precedence. [Guimerà et al.](https://www.seeslab.info/downloads/air-transportation-networks/) · [OurAirports](https://ourairports.com/data/) |
| Ports | An archived World Port Index supplies harbor class, depth and location. The 2001 edition of *Distances Between Ports* confirms period presence by port name and location. Harbor class and depth are proxies for size. The observed traffic figures for the documented anchor ports are separate. [NGA publication 151](https://msi.nga.mil/api/publications/download?key=16694076%2FSFH00000%2FPub151bk.pdf&type=view) · [Archived World Port Index](https://services9.arcgis.com/j1CY4yzWfwptbTWN/arcgis/rest/services/WorldPortIndex_WFL1/FeatureServer/0) |
| Rail sites | Individually sourced hubs cover major networks worldwide. Wikidata supplies additional railway stations with recorded openings by 2000. Article coverage and geographic spread prioritize those additional stations where comparable traffic figures are unavailable. [Wikidata railway project](https://www.wikidata.org/wiki/Wikidata:WikiProject_Railways) |
| Canals | The atlas selects historically documented waterways with known positions and opening or inception dates by 2000. [Wikidata ship canals](https://www.wikidata.org/wiki/Q949819) |

The generator prioritizes country coverage before filling remaining slots by rank. Sites use period evidence for inclusion. Coordinates and names can retain approximations where a harbor or station spans multiple nearby sites. To regenerate the catalog, run `node scripts/prepare-transport-2000.mjs <input-dir>` with `airport_coor.txt`, `global-cities.dat` and `global-net.dat` from the November 2000 aviation archive, `airports.csv` from OurAirports, and `ports-archive.json` from the linked World Port Index service for harbor sizes L, M and S. Convert publication 151 to `pub151-raw.txt` with `pdftotext -raw`. The Wikidata CSV inputs are `rail.csv`, supplementary `stations-XX.csv` files and `canal.csv`. They include the entity URL, English title, ISO alpha-2 country code, WKT coordinates, opening year and sitelink count. The catalog anchors and historical exceptions are committed alongside the generated output.

Port call counts refer to the full harbor in calendar year 2000. The source counts calls by oceangoing container vessels of at least 1,000 gross tons. Port calls, terminal throughput and modeled capacity are different measurements. This atlas displays observed port calls and uses representative markers. The simulation requires additional evidence and route definitions before it can settle traffic at these sites. [U.S. Bureau of Transportation Statistics, world container vessel calls in 2000](https://www.bts.gov/archive/publications/us_international_trade_and_freight_transportation_trends/2003/table_14)

Add sites with a reference confirming operation in 2000 and a point for the site that was in use at the time. For renamed or relocated sites, use the period name and location. Modern extensions can enter later as dated changes once the atlas supports changes over time.

## Updating base geography

Use the Natural Earth v5.1.1 shapefiles with their DBF, SHX, PRJ and encoding sidecars. Place the year-2000 World Bank API responses in the same directory as **pop.json**, **area.json** and **gdp.json**. The generator validates the reference year and the shared outer edges. It uses Mapshaper 0.6.121 as a build-time tool.

Install the preparation tool outside the web dependencies. Create `.local/base-atlas`, `.local/sovereign-atlas` and `.local/compact-atlas`, then prepare the base polygons from the repository root.

    npm install --prefix .local/atlas-tools --ignore-scripts mapshaper@0.6.121
    node scripts/prepare-maps.mjs <input-dir> .local/base-atlas .local/atlas-tools/node_modules/mapshaper/bin/mapshaper

After preparing the calibrated base world below, build the sovereign and compact atlases and publish the territorial administrations with the final scenario.

    node scripts/prepare-sovereign-atlas.mjs .local/base-atlas .local/base-world.json .local/atlas-tools/node_modules/mapshaper/bin/mapshaper .local/sovereign-atlas .local/sovereign-world.json
    node scripts/prepare-compact-atlas.mjs .local/sovereign-atlas .local/sovereign-world.json .local/atlas-tools/node_modules/mapshaper/bin/mapshaper .local/compact-atlas .local/compact-world.json
    node scripts/prepare-atlas-administrations.mjs .local/compact-atlas .local/compact-world.json .local/atlas-tools/node_modules/mapshaper/bin/mapshaper

Use the [World Bank API](https://datahelpdesk.worldbank.org/knowledgebase/articles/898581-api-basic-call-structures) with date=2000, per_page=350 and format=json. Request each indicator separately.

Country, regional and other territory labels are derived from the published polygons in Web Mercator. The preparation script fits horizontal or tilted text inside each territory, accounting for separate land areas and polygon holes. Long names can use two lines, and familiar short country names are used where they improve legibility. The renderer uses the fitted national positions at country zoom and applies collision placement to the region and other territory labels.

To refresh only the labels after updating the published polygons, run:

    node scripts/prepare-labels.mjs web/public/maps .local/sovereign-atlas

## Election rules at the start of 2000

The Earth scenario has 162 legislative calendars and 24 separate presidential calendars. The catalog shares 23 legislative schedule definitions. Of the 57 opening electoral autocracies, 56 have observed first votes. South Sudan uses an estimated schedule for its modern map territory. Observed contests retain their January 2000 regime classification. [ETAD](https://doi.org/10.1016/j.electstud.2025.102964) · [NELDA](https://nelda.co/) · [REIGN](https://oefdatascience.github.io/REIGN.github.io/)

The table below gives the original nine calendar anchors.

| Country | Legislature | Term | Previous poll | First recorded poll after start | Ordinary polling rule in the simulation |
| --- | --- | --- | --- | --- | --- |
| Czechia | Chamber of Deputies | Four years | 20 June 1998, the second day of voting | 15 June 2002, the second day of voting | Third Saturday in June, model convention |
| Germany | Bundestag | Four years | 27 September 1998 | 22 September 2002 | Fourth Sunday in September, model convention |
| Norway | Storting | Four years | 15 September 1997 | 10 September 2001 | Second Monday in September, model convention |
| Japan | House of Representatives | Four years | 20 October 1996 | 25 June 2000 | Fourth Sunday in June, model convention |
| Brazil | Chamber of Deputies | Four years | 4 October 1998 | 6 October 2002 | First Sunday in October |
| Mexico | Chamber of Deputies | Three years | 6 July 1997 | 2 July 2000 | First Sunday in July |
| Sweden | Riksdag | Four years | 20 September 1998 | 15 September 2002 | Third Sunday in September under the 1997 Election Act |
| United Kingdom | House of Commons | Five years maximum | 1 May 1997 | 7 June 2001 | First Thursday in May in the fifth year, model convention |
| United States | House of Representatives | Two years | 3 November 1998 | 7 November 2000 | Tuesday after the first Monday in November |

The scenario stores the law and electoral records for each schedule. A model convention projects a date within an ordinary electoral window when the exact date can vary. The US, Mexican and Brazilian lower-house elections run independently of executive succession. The additional profiles use country-specific historical anchors and shared election schedules. [Japanese constitution](https://www.shugiin.go.jp/internet/itdb_kenpou.nsf/html/kenpou/en/constitution.htm) · [Japanese 2000 election](https://data.ipu.org/election-summary/HTML/2161_00.htm) · [US Constitution, Articles I and II](https://www.archives.gov/founding-docs/constitution-transcript) · [US House election law in 1996](https://www.govinfo.gov/content/pkg/USCODE-1996-title2/html/USCODE-1996-title2-chap1.htm) · [US House election statistics](https://history.house.gov/Institution/Election-Statistics/) · [Mexican election authority historical rolls](https://repositoriodocumental.ine.mx/xmlui/bitstream/handle/123456789/162684/20150619-E-4-3-276-8-1.pdf#page=55) · [Brazilian constitution](https://www.planalto.gov.br/ccivil_03/constituicao/constituicao.htm)

The British five-year rule was a maximum duration for the Parliament, measured from its first meeting. The model uses the recorded 2001 election as the initial anchor and a May convention for future ordinary elections. Sweden uses the four-year cycle and September polling date specified by the law in force at the opening. [British Parliament Act 1911, section 7](https://www.legislation.gov.uk/ukpga/Geo5/1-2/13/section/7/enacted) · [British parliamentary election archive](https://www.parliament.uk/about/how/elections-and-voting/general/previous-general-elections-in-the-uk/) · [Swedish Election Act 1997:157, chapter 1 section 10](https://www.riksdagen.se/sv/dokument-och-lagar/dokument/svensk-forfattningssamling/vallag-1997157_sfs-1997-157/) · [Swedish Election Authority’s 2002 result](https://www.val.se/valresultat-och-statistik/riksdags--region--och-kommunval/tidigare-valresultat) · [Statistics Sweden’s 1998 election archive](https://www.scb.se/hitta-statistik/aldre-statistik/innehall/sveriges-officiella-statistik-sos/valstatistik-19091999/allmanna-valen-1970-1998/)

The expanded catalog uses historical lower-house poll dates from PPEG, Parline and national records. It applies the weekday when a contemporaneous rule is available, including elections in Costa Rica, Estonia, Finland and Latvia. Other calendars add the statutory or estimated interval to the last polling date. The interface identifies estimated terms. Argentina uses its two-year partial renewal interval. A democratic country without an electoral record uses a shared four-year model with an October poll. A deterministic phase offsets its first election. [PPEG election datasets](https://doi.org/10.7910/DVN/5OAH7P) · [IPU Parline](https://data.ipu.org/) · [Parline reuse terms](https://www.ipu.org/terms-use) · [Costa Rican Constitution](https://tse.go.cr/pdf/normativa/constitucion.pdf) · [Estonian Constitution, section 60](https://www.riigiteataja.ee/akt/523042025002) · [Finnish Electoral Act 714/1998](https://www.finlex.fi/fi/lainsaadanto/saadoskokoelma/1998/714) · [Latvian Constitution](https://www.saeima.lv/LapasEnglish/Constitution_Visa.htm)

### Parliamentary governments

| Country | Head of government on 1 January 2000 | Governing parties | Head of state and start of current tenure or term |
| --- | --- | --- | --- |
| Czechia | Prime Minister Miloš Zeman, 17 July 1998 | Czech Social Democratic Party | President Václav Havel, 2 February 1998 |
| Germany | Federal Chancellor Gerhard Schröder, 27 October 1998 | Social Democratic Party and Alliance 90/The Greens | Federal President Johannes Rau, 1 July 1999 |
| Sweden | Prime Minister Göran Persson, 22 March 1996 | Social Democratic Party | Monarch Carl XVI Gustaf, 15 September 1973 |
| United Kingdom | Prime Minister Tony Blair, 2 May 1997 | Labour Party | Monarch Elizabeth II, 6 February 1952 |

- Czechia’s opening date for the Prime Minister refers to his appointment. The government’s members took office on 22 July. The joint parliamentary record gives the date of Havel’s oath for his second five-year term. [Prime Minister’s appointment](https://vlada.gov.cz/cz/clenove-vlady/historie-minulych-vlad/prehled-vlad-cr/1993-2010-cr/milos-zeman/milos-zeman-26644/) · [Cabinet roster](https://vlada.gov.cz/cz/clenove-vlady/historie-minulych-vlad/prehled-vlad-cr/1993-2010-cr/milos-zeman/prehled-clenu-vlady-22--7--1998---12--7--2002--24634/) · [Havel’s oath](https://www.psp.cz/eknih/1996ps/psse/stenprot/002schuz/s002001.htm)
- In Germany the Chancellor took office in October 1998, while the Federal President began a separate five-year term in July 1999. [Chancellor’s election and appointment](https://www.bundesregierung.de/breg-de/suche/gerhard-schroeder-zum-bundeskanzler-gewaehlt-807042) · [Federal President’s oath](https://www.bundesregierung.de/breg-de/service/newsletter-und-abos/bulletin/erklaerung-des-praesidenten-des-deutschen-bundestages-wolfgang-thierse-und-eidesleistung-des-bundespraesidenten-dr-h-c-johannes-rau-782438) · [Basic Law, Article 54](https://www.gesetze-im-internet.de/gg/art_54.html)
- The Swedish and British government and royal archives supply the start dates and initial governing parties. [Swedish prime ministers](https://government.se/how-sweden-is-governed/the-office-of-prime-minister-in-sweden/) · [Carl XVI Gustaf’s accession](https://www.kungahuset.se/english/royal-house/hm-the-king) · [Tony Blair’s appointment](https://www.gov.uk/government/history/past-prime-ministers/tony-blair) · [Elizabeth II’s accession](https://www.royal.uk/queen-elizabeth-iis-accession-and-coronation)

Cabinet-forming schedules resolve the new government from the seat distribution after the poll. The Czech and German presidencies renew independently. The modeled monarchy has an open-ended tenure. Indirect ballots, negotiations and royal succession remain future work.

### Lower-house seats and cabinets

The assembly catalog contains observed opening seat distributions for 73 countries and 500 later contest reference distributions. Of the later records, 275 also identify cabinet groups and an appointment date. The importer adds proportional and constituency tiers where the source reports them separately, groups electoral alliances, and records residual seats separately. Opening counts describe the elected composition. The United Kingdom's 1997 opening figures report 418 Labour seats and one Speaker seat separately. Opening results for Czechia, Germany and Sweden were checked against national publications. [PPEG 2025v1](https://doi.org/10.7910/DVN/5OAH7P) · [PPEG parliamentary codebook](https://ppeg.wzb.eu/www/codebook_ppeg_parl_2025v1.pdf) · [Czech Chamber of Deputies](https://www.psp.cz/eknih/cdrom/ic/pdf/09_tablo.indd.pdf) · [Federal Returning Officer](https://www.bundeswahlleiterin.de/en/bundestagswahlen/1998.html) · [Statistics Sweden](https://share.scb.se/ov9993/data/publikationer/statistik/me/me0103/2003m00/me01sa0301.pdf#page=23) · [UK House of Commons](https://publications.parliament.uk/pa/cm199900/cmsid/e.htm)

The supplemental catalog adds 114 opening chambers and 151 later reference distributions. Most opening party figures come from the IPU election chronicles. Parline provides period chamber names and membership totals. The National Elections Database adds complete chamber distributions, including the Argentine Chamber of Deputies after partial renewals. Appointed seats, reserved places and vacancies are separate groups where the records identify them. The estimates for Belarus, Bhutan, Congo-Brazzaville, Eritrea, Kyrgyzstan and Rwanda are marked per record. The selected chamber can be described even when no election cycle is modeled. [IPU Parline API](https://data.ipu.org/data-tools/api/) · [IPU historical election summaries](https://data.ipu.org/) · [IPU source terms](https://www.ipu.org/terms-use) · [National Elections Database v2.0](https://www.nationalelectionsdatabase.com/data-downloads/)

Haiti and Sudan begin with vacant seats and use scheduled elections to populate their chambers. Eight countries gain their first modeled chamber during play. The effective date is the documented first sitting or establishment of the body. The initial table shows the full membership of the newly convened body or its authorized seats with documented vacancies.

| Territory | Chamber | Effective date | Seats |
| --- | --- | --- | --- |
| Somalia | Transitional National Assembly | 13 August 2000 | 245. [UN independent expert report](https://digitallibrary.un.org/record/436981/files/E_CN.4_2001_105-EN.pdf#page=4) |
| Democratic Republic of the Congo | Constituent and Legislative Assembly | 21 August 2000 | 300. [UN special rapporteur report](https://digitallibrary.un.org/record/435256/files/E_CN.4_2001_40-EN.pdf#page=20) |
| Pakistan | National Assembly | 16 November 2002 | 342, including 70 reserved seats shown separately where the opening result reports the directly elected seats. [National Assembly history](https://www.na.gov.pk/en/content.php?id=75) · [IPU 2002 result](https://data.ipu.org/election-summary/HTML/2241_02.htm) · [Election Commission composition table](https://www.ecp.gov.pk/storage/files/2/Special%20Initiatives%202020-2025/AN%20INTRODUCTION%20BOOK%20Final-A.pdf#page=30) |
| Comoros | Assembly of the Union | 4 June 2004 | 33, including 15 island assembly nominees. [Joint country strategy](https://www.gfmd.org/sites/g/files/tmzbdl1801/files/pfp/mp/scanned_km_csp10_fr.pdf#page=45) · [IPU 2004 result](https://data.ipu.org/election-summary/HTML/2069_04.htm) |
| Brunei | Legislative Council | 25 September 2004 | 21 appointed councillors. [Department of Information](https://www.information.gov.bn/SitePages/Special%20Publication.aspx) · [Contemporary count](https://www.upi.com/Top_News/2004/09/25/Brunei-reconvenes-parliament/26581096159150/) |
| Afghanistan | House of the People | 19 December 2005 | 249 seats elected through individual candidacies. [IPU 2005 result](https://archive.ipu.org/parline-f/reports/arc/1381_05.htm) |
| Myanmar | House of Representatives | 31 January 2011 | 440, including 110 military appointees and four vacant seats. [IPU 2010 election report](https://data.ipu.org/election-summary/HTML/2389_10.htm) |
| South Sudan | National Legislative Assembly | 6 August 2011 | 332. [IPU first legislature report](https://data.ipu.org/election-summary/HTML/2390_11.htm) |

Pakistan uses its maximum five-year term after the recorded 18 February 2008 election. The 2008 benchmark includes reserved seats in the party counts and groups the cabinet's JUI-F participation with its electoral alliance. The Comoros uses a five-year cycle after the first round on 6 December 2009, when 24 of the 33 seats were directly elected under the revised system. Other convening records establish the chamber and its initial membership. Later extraordinary dissolutions, constitutional replacements, executive succession and changes to borders are separate historical events. [Pakistan Constitution, Article 52](https://na.gov.pk/uploads/documents/640b00c9009d8_878.pdf#page=38) · [IPU 2008 result and cabinet](https://data.ipu.org/election-summary/HTML/2241_08.htm) · [Comoros constitutional term](https://www.elibrary.imf.org/view/journals/002/2004/233/article-A002-en.xml) · [IPU 2009 result](https://data.ipu.org/election-summary/HTML/2069_09.htm)

Simulated contests start from the same-year national seat weights when present. Other contests use the preceding chamber. Government support shifts seats between the incumbent bloc and its opponents. Largest-remainder allocation preserves the total number of seats and keeps residual seats separate. Argentina uses a smaller national swing to approximate partial renewal. Tracking individual seat cohorts, constituency ballots, thresholds, midterm vacancies and country-specific formulas remains future work.

The calendar uses the historical coalition when its leading party wins the most seats and the partners have seats in the chamber. It also checks for a single-party majority, a surviving majority cabinet and a viable historical majority before building a coalition from the largest group. A minority cabinet can take office when eligible partners cannot reach a majority. If the modeled cabinet matches the recorded parties near a historical election date, the model can use the recorded appointment date. The default interval is one day for a single-party majority and fourteen days for coalition or minority formation. [Czech government's 2002 coalition agreement](https://vlada.gov.cz/en/za-premierem-a-vladou/coalition-agreement-2600/) · [Czech cabinet dates](https://vlada.gov.cz/cz/clenove-vlady/historie-minulych-vlad/prehled-vlad-cr/1993-2007-cr/vladimir-spidla/prehled-ministru-24636/)

Run `node scripts/prepare-assemblies.mjs <input-dir>` with `ppeg-parl.csv` and `ppeg-gov.csv` from PPEG 2025v1. The script reuses the election calendar and ballot catalog party labels and adds sourced confidence and supply records to the corresponding polls. [Confidence and supply notes](M2.md#confidence-and-supply)

### Opening leaders and electoral autocracies

The observer uses the office title and the affiliation of the officeholder. Opening affiliations come from the opening cabinet, the historical ballot roster or the curated country and office entries in `political-affiliations-2000.json`. Independent candidacies use a published ideological tendency where available, with `Independent (unspecified ideology)` for gaps and `Independent (nonpartisan)` for the relevant ceremonial offices. The same display labels are used for elections, inaugurations and stored dispatches. Candidate identity still supports term limits and save restoration.

The opening world contains named national leaders in all 195 countries. REIGN provides dated leadership records. The 2000s leader index and separately sourced overrides clarify full names, offices and political transitions. East Timor uses the UN transitional administrator. South Sudan and Somalia use regional or faction leadership appropriate to their opening context. Country-specific fictional names fill simulated succession gaps and are stored with the resulting officeholder. [REIGN](https://oefdatascience.github.io/REIGN.github.io/menu/reign_current.html) · [Leader index](https://en.wikipedia.org/wiki/List_of_state_leaders_in_the_2000s) · [United Nations in East Timor](https://peacekeeping.un.org/sites/default/files/past/etimor/UntaetF.htm)

Russia starts with Vladimir Putin as acting president, an independent presidential poll on 26 March 2000 and a Duma poll on 7 December 2003. The 2008 amendment lengthens the next elected presidential and Duma terms to six and five years respectively. The 2015 Duma change moves the projected regular window to the third Sunday in September. Belarus, Iran and Ukraine have separate presidential calendars. Iran shows the Supreme Leader alongside its elected presidency. Flexible polling windows, exceptional transfers of power and later reforms beyond the catalog can produce divergent dates in the game. [Russia's 2000 presidential poll](https://odihr.osce.org/odihr/elections/russia/16275) · [2008 constitutional amendment](https://www.wipo.int/wipolex/en/legislation/details/6774) · [2016 Duma poll](https://odihr.osce.org/odihr/elections/russia/265186) · [Iranian Constitution](https://www.constituteproject.org/constitution/Iran_1989)

Run `node scripts/prepare-leadership-2000.mjs <input-dir>` to rebuild opening leaders and added legislative anchors. The input directory contains the REIGN leader and election exports as `leaders.csv` and `elections.csv`, the countrycode project crosswalk as `countrycode.csv`, ETAD v1 as `etad.csv`, the NELDA 6 tab-separated export as `nelda.tsv`, and the English 2000s leader index saved as `leaders-2000.html`. Then rebuild the candidate catalog to include the new calendars.

### Presidential offices

| Country | President on 1 January 2000 | Current term began | Previous poll | First recorded poll after start | First handover | Ordinary term and eligibility |
| --- | --- | --- | --- | --- | --- | --- |
| Mexico | Ernesto Zedillo | 1 December 1994 | 21 August 1994 | 2 July 2000 | 1 December 2000 | Six years, one term |
| United States | Bill Clinton | 20 January 1997 | 5 November 1996 | 7 November 2000 | 20 January 2001 | Four years, at most two elections to the office in ordinary circumstances |
| Brazil | Fernando Henrique Cardoso | 1 January 1999 | 4 October 1998 | 6 October 2002, first round | 1 January 2003 | Four years, at most two consecutive terms |

- **Mexico.** Article 83 supplied the six-year term, December handover and bar on re-election. The 2000 electoral calendar used the first Sunday in July. [Constitution as published for the 2000 audit](https://www.asf.gob.mx/Trans/Informes/IR2000i/ir2000/Compila2000/leyes/01cepeum/cpeum00.htm) · [Federal Electoral Institute polling rule](https://portalanterior.ine.mx/documentos/TRANSP/docs/consejo-general/acuer-resol/03OCT02/punto7/aop7031002a.htm) · [1994 electoral record](https://portalanterior.ine.mx/documentos/TRANSP/docs/consejo-general/acuer-resol/oct94/AEP2221094A3.htm) · [2000 electoral report](https://portalanterior.ine.mx/documentos/PREP/prep/memorias/libroprep2000.pdf#page=23) · [Zedillo’s inauguration](https://re.sre.gob.mx/rmpe/index.php/rmpe/article/download/1311/1240/1285#page=1)
- **United States.** Federal law scheduled the presidential poll on the Tuesday after the first Monday in November. The 20th and 22nd amendments supply the January handover and ordinary two-election limit. The presidential and House calendars coincide only in presidential election years. [3 U.S.C. § 1, 2000 edition](https://www.govinfo.gov/content/pkg/USCODE-2000-title3/html/USCODE-2000-title3-chap1.htm) · [Constitutional amendments](https://www.archives.gov/founding-docs/amendments-11-27) · [1996 election](https://www.fec.gov/introduction-campaign-finance/election-results-and-voting-information/federal-elections-1996/) · [2000 election](https://www.fec.gov/resources/cms-content/documents/federalelections00.pdf#page=125) · [Clinton’s second inauguration](https://clintonwhitehouse6.archives.gov/1997/01/1997-01-20-presidents-inaugural-address.html)
- **Brazil.** Constitutional Amendment 16 and Election Law 9,504 supplied the four-year term, re-election cap, January handover and October polling date. The model resolves the regular presidential contest on the first polling date and treats a runoff as part of that result. [Constitutional Amendment 16](https://www.planalto.gov.br/ccivil_03/constituicao/emendas/emc/emc16.htm) · [Election Law 9,504](https://www.planalto.gov.br/ccivil_03/leis/l9504compilado.htm) · [2002 electoral timetable](https://www.tse.jus.br/legislacao/compilada/res/2002/resolucao-no-20-997-de-26-de-fevereiro-de-2002) · [Previous polls and Cardoso’s terms](https://www.tse.jus.br/servicos-eleitorais/glossario/termos/eleicao-direta)

The additional presidential calendars cover Austria, Bulgaria, Colombia, Costa Rica, Cyprus, the Dominican Republic, Finland, France, Ghana, Lithuania, Poland, Portugal, Romania, Slovakia, Slovenia and South Korea. Each calendar starts from observed dates. Later polls follow the term in force, with statutory polling days where available and recurring windows for flexible schedules. The game resolves presidential results at the first modeled poll and applies consecutive and lifetime term limits where configured. [France’s Article 6 in force in January 2000](https://www.legifrance.gouv.fr/loda/article_lc/LEGIARTI000006527461/1999-01-26) · [Ghana’s Constitution](https://osp.gov.gh/media/Resources/constitutionofghana.pdf) · [South Korea’s Constitution, Article 70](https://elaw.klri.re.kr/eng_mobile/viewer.do?hseq=1&key=1&type=part)

| Country | Amendment effective date | Application |
| --- | --- | --- |
| France | 3 October 2000 | Seven years for the sitting term and five years from the 2002 election. The recurring model polls on the first Sunday on or after 21 April, within the constitutional window for the projected 17 May handover. [Term amendment](https://www.legifrance.gouv.fr/jorf/id/JORFTEXT000000219201) · [Article 7](https://www.legifrance.gouv.fr/loda/id/JORFTEXT000000571356/2000-10-03) |
| France | 25 July 2008 | Two consecutive terms at later contests. [Article 6](https://www.legifrance.gouv.fr/codes/article_lc/LEGIARTI000019241002) |
| Romania | 29 October 2003 | Four years for the sitting term and five years from the 2004 election. The opening officeholder is Emil Constantinescu. The model uses the recorded 26 November 2000 first round and 20 December handover and projects later polls on the fourth Sunday of November. Actual later dates varied. [Opening constitution](https://www.cdep.ro/ords/pls/dic/act_show?ida=1&idl=2&tit=0) · [Handover in the Official Gazette](https://upload.wikimedia.org/wikipedia/commons/9/9a/Monitorul_Oficial_al_Rom%C3%A2niei._Partea_I_2000-12-20%2C_nr._685.pdf#page=1) · [Article 155](https://www.cdep.ro/ords/pls/dic/site.page?id=371&idl=2&par1=8) |
| Brazil | 29 September 2021 | The 2022 contest keeps the 1 January 2023 handover. The shift to 5 January begins with the inauguration after the 2026 election. [Constitutional Amendment 111, Articles 4–6](https://www.planalto.gov.br/ccivil_03/constituicao/emendas/emc/emc111.htm) |

### Parties and candidates

The committed ballot catalog covers 75 countries, with 635 contest-year lists and 997 distinct names across 60 countries. It uses PPEG’s October 2025 release and verified supplements through 2026. Presidential ballots use candidate and party records. Parliamentary ballots use parties and alliances with at least one seat or 2% of recorded votes, plus identified heads of government or verified party leaders and nominees. Parliamentary officeholder names represent eligible in-game choices for their parties. The catalog focuses on national leadership and aggregates parliamentary races by party. [Krause, Döring and Stoppe, PPEG 2025v1, Harvard Dataverse, CC0 1.0](https://doi.org/10.7910/DVN/5OAH7P)

The game looks up the contest year at polling and can reuse the previous year's ballot for a one-year gap. Presidential and generic legislative contests favor the incumbent party when government support reaches 50%. The remaining choice is a reproducible draw weighted by recorded vote shares and adjusted for eligibility. A missing ballot uses the applicable generic outcome. Early elections, nomination dates, vote transfers, separate runoff rounds, upper houses and cabinet negotiations are future work.

The supplement records verified nominees, including Romanian candidates from November 2024 and the repeat election of May 2025. The regular calendar uses the list for the simulated polling year. Exceptional election reruns remain a separate roadmap item. [Romania’s November 2024 contest](https://www.osce.org/files/f/documents/9/1/587160.pdf#page=3) · [Repeat election of May 2025](https://odihr.osce.org/odihr/elections/romania/600295)

Other supplements cover the 2025 Czech and German parliamentary elections, the 2026 parliamentary elections in Denmark, Hungary, Latvia, Slovenia and Sweden, and the 2026 presidential contests in Brazil, Colombia, Costa Rica and Portugal. [German Bundestag candidate reference](https://www.bundestag.de/resource/blob/196252/16447c0f37e70d24b9de28994f920686/Kapitel_06_05_Kanzlerkandidatur__Partei-_und_Fraktionsvorsitz-data.pdf) · [Swedish Riksdag government formation records](https://www.riksdagen.se/sv/sa-fungerar-riksdagen/demokrati/sa-bildas-regeringen/tidigare-regeringsbildningar-och-statsministrar/) · [Brazilian TSE candidate register](https://www.tse.jus.br/comunicacao/noticias/2026/Setembro/eleicoes-2026-tem-12-candidaturas-na-disputa-pela-presidencia-da-republica) · [Portuguese CNE presidential candidates](https://www.cne.pt/content/eleicao-para-o-presidente-da-republica-2026-2o-sufragio) · [Costa Rican TSE declaration](https://www.tse.go.cr/juris/relevantes/1876-E11-2026.html)

To rebuild the ballot catalog, extract the parliamentary, presidential and government CSV exports from PPEG 2025v1 into an input directory as `ppeg-parl.csv`, `ppeg-pres.csv` and `ppeg-gov.csv`. The generator also reads `data/catalogs/candidate-supplement.json`.

    node scripts/prepare-election-candidates.mjs <input-dir>

The simulation loads the generated catalog and the maintained calendar definitions from `data/catalogs`. The PPEG source packages stay in the preparation directory.

Each optional legislative term amendment supplies an effective date and a new term in years. The schedule recalculates from the last election when the amendment takes effect. An overdue poll takes place on the effective date. Archived snapshots preserve the schedule and law that applied at their own dates. The preparation script applies the expanded election and leadership profiles in `data/catalogs/elections-2000.json` to the global scenario.

## Preparing the global scenario

The authored starting values, currencies and Czech energy example are in [world-start.json](../data/fixtures/world-start.json). The generated Earth scenario is [00-world.json](../data/scenarios/00-world.json). The normal simulator runs offline.

To regenerate the model, use the country and subdivision map assets and collect these World Bank V2 responses for year 2000. Request each indicator separately with per_page=350 and format=json.

| File | Indicator |
| --- | --- |
| population.json | SP.POP.TOTL, national population |
| area.json | AG.LND.TOTL.K2, land area |
| gdp.json | NY.GDP.MKTP.CD, GDP in current USD |
| industry.json | NV.IND.TOTL.ZS, industry share |
| exchange.json | PA.NUS.FCRF, official exchange rate |
| energy.json | EG.USE.PCAP.KG.OE, annual energy use per resident |
| imports.json | EG.IMP.CONS.ZS, net energy imports as a share of energy use |
| unemployment.json, nationalUnemployment.json | SL.UEM.TOTL.ZS, SL.UEM.TOTL.NE.ZS, modeled ILO and national unemployment |
| laborForce.json | SL.TLF.TOTL.IN, size of the labor force |
| consumption.json, gdpPpp.json | NE.CON.PCAP.PP.CD, NY.GDP.PCAP.PP.CD, PPP household consumption and GDP per resident |
| lifeExpectancy.json | SP.DYN.LE00.IN, life expectancy at birth |
| schoolNet.json, schoolGross.json | SE.SEC.NENR, SE.SEC.ENRR, net and gross secondary enrollment |
| health.json | SH_UHC_SCI, WHO essential health service coverage index |
| taxRevenue.json, incomeTaxShare.json, goodsTaxShare.json | GC.TAX.TOTL.GD.ZS, GC.TAX.YPKG.RV.ZS, GC.TAX.GSRV.RV.ZS, tax revenue and its composition |
| deposit.json, inflation.json | FR.INR.DPST, FP.CPI.TOTL.ZG, deposit rates and consumer inflation |

Add countries.json from the World Bank country endpoint with the same page size and currencies.json from CLDR JSON v48.0.0 supplemental currencyData.json. Save the [IMF gross public debt API response](https://www.imf.org/external/datamapper/api/v1/GGXWDG_NGDP?periods=2000) as debt.json and the [BIS monthly policy-rate CSV](https://stats.bis.org/api/v1/data/WS_CBPOL/M/all?startPeriod=1999-12&endPeriod=2000-01&format=csvfile) as bis.csv. Save the political-regime CSV as regimes.csv. To rebuild the flag sprite, unpack the Flag Icons v7.5.0 package into the input directory under package/flags/4x3.

    node scripts/prepare-world.mjs <input-dir> .local/base-atlas .local/base-world.json

The generator applies national population, land area, annual GDP, industry share and debt to the opening simulation. It keeps the authored Czech distribution across regions and estimates other regional shares using polygon area. The energy model uses observed energy use and net imports where available. It estimates the link volumes and origin regions and retains the authored Czech disruption links. The opening observations anchor the month-by-month simulation. Closed sector accounts, government behavior, energy coverage and balances are simulation results.

- Employment is the employed share of the labor force. The internationally comparable ILO estimates take precedence, followed by national data. The internal workforce uses labor force divided by total population. Taiwan uses the year-2000 DGBAS labor survey. [World Development Indicators labor series](https://datatopics.worldbank.org/world-development-indicators/themes/economy.html) · [Taiwan DGBAS manpower survey](https://ws.dgbas.gov.tw/public/attachment/272016123171.pdf#page=2)
- Purchasing power is the household consumption index on a common PPP basis. The world consumption per resident in 2000 is 100. Missing consumption is estimated from PPP GDP with the consumption share of comparable countries, or from nearby comparable countries if PPP GDP is missing.
- Satisfaction uses the published year-2000 survey results where available and rescales them from 0–10 to 0–100. The [opening satisfaction catalog](../data/catalogs/life-satisfaction-2000.json) contains 38 annual observations from Trends in Nations, worksheet M, and 151 period observations from States of Nations, series HappinessLS10.11_2000s. The annual column uses national series ordered by the number of response choices and the period average supplies an estimate when an annual observation is missing. Remaining gaps use comparable countries. Government support is initialized as 12 plus 70% of satisfaction as a game estimate. [R. Veenhoven, Trends in Nations, Erasmus University Rotterdam](https://worlddatabaseofhappiness.eur.nl/related-sources/data-set-trends-in-nations/what-is-this-data-file-trends-in-nations/) · [R. Veenhoven, States of Nations, Erasmus University Rotterdam](https://worlddatabaseofhappiness.eur.nl/related-sources/summary-datafile-states-of-nations/)
- School coverage is based on secondary enrollment, using the net rate where available. Gross rates and the WHO service-coverage index are capped at the scale limits. Countries inherit the national starting value across their modeled regions.
- Debt uses IMF gross government debt as a share of GDP. The model uses OECD effective personal income tax for a single person earning the average wage and opening standard VAT rates where published. Other opening rates are estimated from tax receipts and broad wage or consumption bases. The US sales tax rate uses national state and local general sales collections divided by consumption. The simulation uses a single rate per tax type. [IMF World Economic Outlook](https://www.imf.org/external/datamapper/GGXWDG_NGDP@WEO) · [OECD Taxing Wages, table 6.10](https://www.oecd.org/en/publications/taxing-wages-2021_83a87978-en/full-report/component-9.html) · [OECD Consumption Tax Trends, table 3.5](https://www.oecd.org/content/dam/oecd/en/publications/reports/2001/12/consumption-tax-trends-2001_g1ghgcc5/ctt-2001-en.pdf#page=16) · [US Census state and local finances](https://www.census.gov/content/dam/Census/library/publications/2003/econ/00allpub.pdf#page=14)
- Opening policy rates use December 1999 closing observations from the BIS and the Bank of Japan's zero-rate decision. Deposit rates, inflation and peer estimates fill gaps. Local exchange rates use WDI annual averages where available in compatible units and apply known redenominations. Opening parity serves as the accounting unit for currencies without a compatible observation. Taiwan uses its published year-2000 population, GDP and exchange rate. [BIS policy rates](https://data.bis.org/topics/CBPOL) · [Bank of Japan's 1999 policy](https://www2.boj.or.jp/archive/en/announcements/press/koen_1999/ko990921a.htm) · [IMF exchange-rate metadata](https://data.imf.org/Datasets/ER)

For other missing national observations, the generator estimates values from up to five comparable territories using geographic distance, purchasing power or income, and life expectancy. Very small and uninhabited atlas units receive a positive simulated population to keep accounts defined. Political classifications use published regime data. Survey and statistical provenance stays in the repository documentation.

The political palette assigns a unique RGB color globally and prioritizes contrast across shared edges. A thematic indicator switches to the combined or physical map view.

Source datasets and methods are recorded here. The application displays the current selected simulation state, with a separate optional layer for historical transport facilities.

[World Bank indicator API](https://datahelpdesk.worldbank.org/knowledgebase/articles/898599-indicator-api-queries) · [Unicode CLDR](https://unicode.org/reports/tr35/tr35.html) · [Regimes of the World from Our World in Data](https://ourworldindata.org/grapher/political-regime) · [Taiwan GDP](https://ws.dgbas.gov.tw/001/Upload/464/relfile/10866/235856/nie.pdf#page=2) · [Taiwan economic indicators](https://www.moeaea.gov.tw/ecw/main/content/wHandMenuFile.ashx?file_id=1473#page=1)
