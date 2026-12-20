// ISO 3166-1 codes for the opening roster. Flag artwork is independent of country identity.
export const regionCodes: Record<string, string> = {
  AFG:'AF', AGO:'AO', ALB:'AL', AND:'AD', ARE:'AE', ARG:'AR', ARM:'AM', ATG:'AG',
  AUS:'AU', AUT:'AT', AZE:'AZ', BDI:'BI', BEL:'BE', BEN:'BJ', BFA:'BF', BGD:'BD',
  BGR:'BG', BHR:'BH', BHS:'BS', BIH:'BA', BLR:'BY', BLZ:'BZ', BOL:'BO', BRA:'BR',
  BRB:'BB', BRN:'BN', BTN:'BT', BWA:'BW', CAF:'CF', CAN:'CA', CHE:'CH', CHL:'CL',
  CHN:'CN', CIV:'CI', CMR:'CM', COD:'CD', COG:'CG', COK:'CK', COL:'CO', COM:'KM',
  CPV:'CV', CRI:'CR', CUB:'CU', CYP:'CY', CZE:'CZ', DEU:'DE', DJI:'DJ', DMA:'DM',
  DNK:'DK', DOM:'DO', DZA:'DZ', ECU:'EC', EGY:'EG', ERI:'ER', ESP:'ES', EST:'EE',
  ETH:'ET', FIN:'FI', FJI:'FJ', FRA:'FR', FSM:'FM', GAB:'GA', GBR:'GB', GEO:'GE',
  GHA:'GH', GIN:'GN', GMB:'GM', GNB:'GW', GNQ:'GQ', GRC:'GR', GRD:'GD', GTM:'GT',
  GUY:'GY', HND:'HN', HRV:'HR', HTI:'HT', HUN:'HU', IDN:'ID', IND:'IN', IRL:'IE',
  IRN:'IR', IRQ:'IQ', ISL:'IS', ISR:'IL', ITA:'IT', JAM:'JM', JOR:'JO', JPN:'JP',
  KAZ:'KZ', KEN:'KE', KGZ:'KG', KHM:'KH', KIR:'KI', KNA:'KN', KOR:'KR', KWT:'KW',
  LAO:'LA', LBN:'LB', LBR:'LR', LBY:'LY', LCA:'LC', LIE:'LI', LKA:'LK', LSO:'LS',
  LTU:'LT', LUX:'LU', LVA:'LV', MAR:'MA', MCO:'MC', MDA:'MD', MDG:'MG', MDV:'MV',
  MEX:'MX', MHL:'MH', MKD:'MK', MLI:'ML', MLT:'MT', MMR:'MM', MNE:'ME', MNG:'MN',
  MOZ:'MZ', MRT:'MR', MUS:'MU', MWI:'MW', MYS:'MY', NAM:'NA', NER:'NE', NGA:'NG',
  NIC:'NI', NIU:'NU', NLD:'NL', NOR:'NO', NPL:'NP', NRU:'NR', NZL:'NZ', OMN:'OM',
  PAK:'PK', PAN:'PA', PER:'PE', PHL:'PH', PLW:'PW', PNG:'PG', POL:'PL', PRK:'KP',
  PRT:'PT', PRY:'PY', QAT:'QA', ROU:'RO', RUS:'RU', RWA:'RW', SAH:'EH', SAU:'SA',
  SDN:'SD', SDS:'SS', SEN:'SN', SGP:'SG', SLB:'SB', SLE:'SL', SLV:'SV', SMR:'SM',
  SOM:'SO', SRB:'RS', STP:'ST', SUR:'SR', SVK:'SK', SVN:'SI', SWE:'SE', SWZ:'SZ',
  SYC:'SC', SYR:'SY', TCD:'TD', TGO:'TG', THA:'TH', TJK:'TJ', TKM:'TM', TLS:'TL',
  TON:'TO', TTO:'TT', TUN:'TN', TUR:'TR', TUV:'TV', TWN:'TW', TZA:'TZ', UGA:'UG',
  UKR:'UA', URY:'UY', USA:'US', UZB:'UZ', VAT:'VA', VCT:'VC', VEN:'VE', VNM:'VN',
  VUT:'VU', WSM:'WS', YEM:'YE', ZAF:'ZA', ZMB:'ZM', ZWE:'ZW',
}

const cs = new Intl.DisplayNames(['cs'], { type: 'region' })
const historicalNames: Record<string,string> = {
  CSK:'Československo', USE:'Spojené státy evropské', CAT:'Katalánsko', TIB:'Tibet', QUE:'Québec',
  BAS:'Baskicko', COR:'Korsika', FLA:'Vlámsko', ACE:'Aceh', KRD:'Irácký Kurdistán', SCO:'Skotsko', WLS:'Wales', CRN:'Cornwall',
  XGL:'Grónsko', XFO:'Faerské ostrovy', XAL:'Alandy', GAL:'Galicie', CNY:'Kanárské ostrovy', BLX:'Baleáry', BRT:'Bretaň',
  WAL:'Valonsko', BRU:'Brusel', BAV:'Bavorsko', VNT:'Benátsko', SRD:'Sardinie', SIC:'Sicílie', AZO:'Azory', MAD:'Madeira',
  VOJ:'Vojvodina', ABK:'Abcházie', CHC:'Čečensko', TAT:'Tatarstán', BSH:'Baškortostán', SAK:'Jakutsko', KLG:'Kaliningrad',
  XIN:'Sin-ťiang', XHK:'Hongkong', WPA:'Západní Papua', SBH:'Sabah', SRW:'Sarawak', BAL:'Balúčistán', SND:'Sindh',
  NAG:'Nágáland', ASS:'Ásám', XSH:'Šanský stát', KAC:'Kačjinský stát', BOU:'Bougainville', XNC:'Nová Kaledonie',
  XPF:'Francouzská Polynésie', WAU:'Západní Austrálie', SML:'Somaliland', ZAN:'Zanzibar', CAB:'Cabinda', KAT:'Katanga',
  BIA:'Biafra', AMB:'Ambazonie', XPR:'Portoriko', HAW:'Havaj', ABT:'Alberta', SBR:'Jižní Brazílie', UIR:'Sjednocené Irsko',
  ROM:'Rumunsko a Moldavsko', UKO:'Sjednocená Korea', ALK:'Albánie a Kosovo', NDF:'Severská federace', BNX:'Federace Beneluxu',
  BTF:'Baltská federace', IBF:'Pyrenejská federace', EAF:'Východoafrická federace', SGB:'Senegambie',
  CAM:'Středoamerická federace', GCO:'Velká Kolumbie', ANZ:'Australasijská federace', MSG:'Malajsie a Singapur',
  ECF:'Východokaribská federace',
  TLS:'Východní Timor', SRB:'Svazová republika Jugoslávie', KOS:'Kosovo',
  MKD:'Republika Makedonie', SWZ:'Svazijsko', PSX:'Palestina',
}
const translated = new Map<string, string>()
export function czechName(id?:string) {
  if (id && Object.hasOwn(historicalNames,id)) return historicalNames[id]
  const code = id && regionCodes[id]
  if (!code) return undefined
  const cached = translated.get(code)
  if (cached) return cached
  const name = cs.of(code)
  if (name) translated.set(code, name)
  return name
}
