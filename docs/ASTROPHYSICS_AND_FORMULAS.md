# Astrophysics Models, Papers & Formula Sources

> **Living Document**: Every physical constant, scaling relation, analytic profile, and radiative-transfer formula implemented in the codebase is indexed here alongside its source file and peer-reviewed reference. Append new formulas using the template in **Section 10** as new scales and physics modules are added.

---

## 1. Cosmology & Physical Constants

**Source files**: [`src/UI/Utils/AstronomicalUnits.cs`](../src/UI/Utils/AstronomicalUnits.cs), [`src/UniverseMap/GenerationContext.cs`](../src/UniverseMap/GenerationContext.cs), [`src/UniverseMap/GalaxyClusterMultiMesh/GalaxyCluster.cs`](../src/UniverseMap/GalaxyClusterMultiMesh/GalaxyCluster.cs)

| Constant / Parameter | Value in Code | Reference |
| --- | --- | --- |
| Astronomical Unit (`MetersPerAU`) | $149{,}597{,}870{,}700\ \text{m}$ | IAU 2012 Resolution B2 (exact) |
| Nominal Solar Radius (`MetersPerSolarRadius`) | $6.957 \times 10^{8}\ \text{m}$ | IAU 2015 Resolution B3 |
| Nominal Equatorial Earth Radius (`MetersPerEarthRadius`) | $6{,}378{,}100\ \text{m}$ | IAU 2015 Resolution B3 |
| Light-Year (`MetersPerLightYear`) | $9{,}460{,}730{,}472{,}580{,}800\ \text{m}$ | IAU Julian year ($365.25\ \text{d}$) |
| Parsec (`AuPerParsec`) | $648{,}000 / \pi\ \text{AU}$ | IAU 2015 Resolution B2 |
| Solar Mass (`KilogramsPerSolarMass`) | $1.98847 \times 10^{30}\ \text{kg}$ | IAU nominal solar mass |
| Solar Luminosity (`ErgPerSecondPerSolarLuminosity`) | $3.828 \times 10^{33}\ \text{erg s}^{-1}$ | IAU 2015 Resolution B3 |
| Energy–Temperature (`KelvinPerKeV`) | $1.160451812 \times 10^{7}\ \text{K keV}^{-1}$ | CODATA $e / k_B$ |
| Default Flat $\Lambda$CDM Cosmology | $H_0 = 70\ \text{km s}^{-1}\text{ Mpc}^{-1}$, $\Omega_m = 0.30$, $\Omega_\Lambda = 0.70$, $t_0 = 13.0\ \text{Gyr}$ | Configurable in `GenerationContext` |
| Critical Density (`CriticalDensityH70`) | $\rho_c(h=0.70) = 1.36 \times 10^{11}\ M_\odot\ \text{Mpc}^{-3}$, scaled as $(h / 0.70)^2$ | Standard Friedmann $\rho_c = 3H_0^2 / (8\pi G)$ |
| Cluster Map Scale (`MpcPerGalaxyClusterUnit`) | $1\ \text{u} = 100\ \text{Mpc}$ | Simulation scale convention |

---

## 2. Cosmic Web Filament Field

**Source files**: [`src/shaders/compute_clusters.glsl`](../src/shaders/compute_clusters.glsl), [`src/shaders/compute_filament.glsl`](../src/shaders/compute_filament.glsl)

Procedural approximation of the large-scale cosmic web (nodes, filaments, walls, and voids):

- **Domain-warped 3D fBM**:
  $$\mathbf{p}' = \mathbf{p} + 1.2\,\bigl(\operatorname{fBM}_1(0.8\mathbf{p} + \mathbf{o}_1),\ \operatorname{fBM}_2(0.8\mathbf{p} + \mathbf{o}_2),\ \operatorname{fBM}_3(0.8\mathbf{p} + \mathbf{o}_3)\bigr)$$
- **Worley Cellular Filament Density**: Evaluates squared distances $F_1 \le F_2 \le F_3 \le F_4$ to the four nearest jittered lattice sites (**Worley 1996** cellular texturing):
  $$v_1 = \left(\sqrt{F_1 / F_3}\right)^{20}, \qquad v_2 = \left(\sqrt{F_1 / F_4}\right)^{20}, \qquad \rho_{\text{fil}} = 0.25\,v_1 + 0.75\,v_2$$
  High exponents sharpen cell edges and junctions into filamentary bridges and node peaks resembling cosmic-web Voronoi/Delaunay skeletons.
- **Filament Orientation Alignment**: Cluster major axes are aligned toward the local filament direction controlled by `FilamentAlignmentStrength` (default `0.7`).

---

## 3. Galaxy Cluster Astrophysics

**Source file**: [`src/UniverseMap/GalaxyClusterMultiMesh/GalaxyCluster.cs`](../src/UniverseMap/GalaxyClusterMultiMesh/GalaxyCluster.cs)

### 3.1 Virial Radius & Halo Mass ($R_{200}, M_{200}$)

$$R_{200} = r_{\text{Mpc}}\,\varepsilon^{1/3}, \qquad M_{200} = \frac{4}{3}\pi (200\,\rho_c)\,R_{200}^{3} \cdot 10^{\delta_M} \cdot s_M$$

where $\varepsilon = \max(1, \text{Elongation})$, $\delta_M \sim \mathcal{N}(0, 0.08^2)$ clamped to $[-0.22, 0.22]$, and $s_M = \text{ClusterMassScale}$.

### 3.2 Exact Flat $\Lambda$CDM Cosmic Time & Formation Age

For a flat universe with $\Omega_m + \Omega_\Lambda = 1$, exact cosmic time at redshift $z$ is:

$$t(z) = t_0\,\frac{\operatorname{arsinh}\!\left(\sqrt{\Omega_\Lambda / \Omega_m}\,(1+z)^{-3/2}\right)}{\operatorname{arsinh}\!\left(\sqrt{\Omega_\Lambda / \Omega_m}\right)}$$

Hierarchical formation redshift scales with $\log_{10}(M_{200}/10^{14}\,M_\odot)$ and elongation (massive/merging halos assemble later):

$$\ln(1 + z_f) = 0.68 - 0.24 \log_{10}\!\left(\frac{M_{200}}{10^{14}\,M_\odot}\right) - 0.18(\varepsilon - 1.35) + \delta_t, \qquad t_{\text{age}} = t_0 - t(z_f)$$

### 3.3 ICM Metallicity & Baryon Budget

$$[\text{Fe/H}] = -0.72 + 0.46\,\frac{t_{\text{age}}}{t_0} + 0.16 \tanh\!\left(\frac{\log_{10}(M_{200}/10^{14}\,M_\odot)}{1.1}\right) + \delta_Z + \Delta_Z$$

$$f_{\text{gas}} = \operatorname{clamp}\!\left(0.115 + 0.016\log_{10} M_{14} + \delta_g,\ 0.075,\ 0.145\right)$$
$$f_{*} = \operatorname{clamp}\!\left(0.022 - 0.006\log_{10} M_{14} + \delta_*,\ 0.009,\ 0.040\right), \qquad f_{\text{DM}} = 1 - f_{\text{gas}} - f_{*}$$

### 3.4 Virial & X-Ray Scaling Relations

- **Velocity Dispersion** — **Evrard et al. (2008)**:
  $$\sigma_v = 1082.9 \left(\frac{h\,M_{200}}{10^{15}\,M_\odot}\right)^{0.3361}\ \text{km s}^{-1}$$
- **ICM Temperature & X-Ray Luminosity** — **Pratt et al. (2009)** (REXCESS-calibrated):
  $$T_X = 6.17\left(\frac{\sigma_v}{1000\ \text{km s}^{-1}}\right)^2\ \text{keV}, \qquad L_X = 10^{44}\left(\frac{T_X}{3\ \text{keV}}\right)^{2.70}\ \text{erg s}^{-1}$$
- **Cluster Richness**:
  $$N_{\text{gal}} = \operatorname{round}\!\left(28 \left(\frac{M_{200}}{10^{14}\,M_\odot}\right)^{0.85} \cdot 10^{\delta_N} \cdot s_N\right)$$

### 3.5 Classification & Dynamical State

- Mass tiers: `GALAXY GROUP` ($<5\times 10^{13}\,M_\odot$), `GALAXY CLUSTER` ($<3\times 10^{14}$), `RICH CLUSTER` ($<10^{15}$), `MASSIVE CLUSTER` ($\ge 10^{15}$).
- Dynamical state: `RELAXED` ($\varepsilon < 1.30$ and $t_{\text{age}} > 0.5\,t_0$), `MERGING` ($\varepsilon > 1.75$ or $t_{\text{age}} < \frac{3.5}{13}t_0$), else `SEMI-RELAXED`.

---

## 4. Member Galaxy Population

**Source file**: [`src/UniverseMap/GalaxyClusterMultiMesh/Galaxy.cs`](../src/UniverseMap/GalaxyClusterMultiMesh/Galaxy.cs)

### 4.1 NFW Radial Profile & Concentration

**Navarro, Frenk & White (1996, 1997)**:

$$c(M_{200}, t_{\text{age}}) = \operatorname{clamp}\!\left(4.5\left(\frac{M_{200}}{10^{14}\,M_\odot}\right)^{-0.10}\left(\frac{t_{\text{age}}}{6\ \text{Gyr}}\right)^{0.25} s_c,\ 1.5,\ 15.0\right)$$

Normalized enclosed-mass CDF inverted via 10-iteration bisection (`SampleNfwRadius`):

$$F(r) = \frac{\ln(1 + c r) - \frac{c r}{1 + c r}}{\ln(1 + c) - \frac{c}{1 + c}}, \qquad r \in [0, 1]$$

Index `0` is always the Brightest Cluster Galaxy (BCG) placed near the potential minimum (`maxBcgR = 0.04` relaxed, `0.07` semi-relaxed, `0.12` merging).

### 4.2 Schechter Stellar Mass Function & BCG Mass

**Schechter (1976)** (sampled by rejection in $\log_{10} M_*$ over `[GalaxyLogMassMin, GalaxyLogMassMax]`):

$$\phi(x)\,d(\log M) \propto x^{\alpha + 1} e^{-x}, \qquad x = \frac{M_*}{M^*}, \qquad M^*_{\text{default}} = 6.5\times 10^{10}\,M_\odot,\ \alpha = -1.15$$

BCG stellar mass scales as $M_{*,\text{BCG}} = 4.5\times 10^{11}\,(M_{200}/10^{14}\,M_\odot)^{0.42}\cdot 10^{\delta_{\text{BCG}}}\cdot s_{\text{BCG}}$.

### 4.3 Morphology–Density & Mass-Quenching Relation

**Dressler (1980)** empirical trend with radial quenching and mass bias:

$$P(\text{early}) = \operatorname{clamp}\!\left(0.84 - 0.56\,r + 0.14\,(\log_{10} M_* - 10) + 0.02\,(t_{\text{cluster}} - 6) + b_{\text{early}},\ 0.05,\ 0.98\right)$$

Early-type splits into `Elliptical (E)` vs. `Lenticular (S0)` via $P(E|\text{early}) = \operatorname{clamp}(0.58 - 0.30\,r + 0.12(\log_{10} M_* - 10), 0.25, 0.85)$; late-type splits into `Irregular (Irr)` ($M_* < 1.5\times 10^9\,M_\odot$ and $r > 0.45$) vs. `Spiral (S)`.

### 4.4 Stellar Mass–Metallicity Relation

**Gallazzi et al. (2005)**:

$$[\text{Fe/H}] = \operatorname{clamp}\!\left(-0.08 + 0.42\tanh\!\left(\frac{\log_{10} M_* - 10.0}{1.1}\right) + 0.25\,([\text{Fe/H}]_{\text{ICM}} + 0.40) + \delta_Z + \Delta_Z,\ -1.40,\ 0.35\right)$$

### 4.5 Stellar Mass–Size Relation

**van der Wel et al. (2014)**:

$$R_e = \begin{cases} 5.2 \left(\dfrac{M_*}{5\times 10^{10}\,M_\odot}\right)^{0.22} 10^{\delta_R}\ \text{kpc} & \text{late-type (S, Irr)} \\[8pt] 2.6 \left(\dfrac{M_*}{5\times 10^{10}\,M_\odot}\right)^{0.75} 10^{\delta_R}\ \text{kpc} & \text{early-type (cD, E, S0)} \end{cases}$$

### 4.6 Star Formation Rate

- Late-type main sequence: $\text{SFR} = 1.8\,(M_*/3\times 10^{10})^{0.75}\,(4/\max(t_{\text{age}}, 0.8))^{1.2}\cdot 10^{\delta_{\text{SFR}}}\ M_\odot\text{ yr}^{-1}$ (clamped to $[0.05, 120]$).
- Quiescent early-type: $0.001\text{–}0.050\ M_\odot\text{ yr}^{-1}$ (BCG) or $0.002\text{–}0.080\ M_\odot\text{ yr}^{-1}$ (E/S0).

### 4.7 Color Index ($B-V$) & Effective Temperature

**Ballesteros (2012)** analytic blackbody formula in `EstimateColorFromAge(...)` (shared with `GalaxyVolumeGenerator`):

$$B - V = \operatorname{clamp}\!\left(0.08 + 0.82\log_{10}(\max(t_{\text{age}}, 0.5)) + 0.14[\text{Fe/H}] - \Delta_{\text{late}},\ -0.05,\ 1.15\right)$$

$$T_{\text{eff}} = 4600\left(\frac{1}{0.92(B-V) + 1.7} + \frac{1}{0.92(B-V) + 0.62}\right)\ \text{K}$$

Converted to sRGB using Tanner Helland's blackbody piecewise-logarithmic approximation with configurable luminance-preserving saturation.

---

## 5. Galaxy 3D Internal Structure

**Source files**: [`src/UniverseMap/GalaxyClusterMultiMesh/Galaxy.cs`](../src/UniverseMap/GalaxyClusterMultiMesh/Galaxy.cs) (`ComputeStructureParameters`), [`src/GalaxyView/GalaxyVolumeGenerator.cs`](../src/GalaxyView/GalaxyVolumeGenerator.cs)

### 5.1 Deprojected 3D Sérsic Profile (Bulges, Ellipticals & BCGs)

**Sérsic (1963)**, **Prugniel & Simien (1997)** ($b_n$), and **Lima Neto, Gerbal & Márquez (1999)** ($p_n$):

$$b_n \approx 2n - \frac{1}{3} + \frac{0.009876}{n}, \qquad p_n \approx 1 - \frac{0.6097}{n} + \frac{0.05463}{n^2}$$

$$\rho_{\text{bulge}}(m) \propto \left(\frac{m}{R_{e,b}}\right)^{-p_n} \exp\!\left(-b_n\left(\frac{m}{R_{e,b}}\right)^{1/n}\right), \qquad m = \sqrt{x^2 + (z/q)^2 + (y/s)^2 + \epsilon^2}$$

- Core-to-$R_e$ contrast normalized with `bulgeAmp = bToT * 0.95 / exp(-b_n)` and peak cap `bulgeMaxRaw = bToT * 7.5` (~8:1 peak-to-$R_e$ contrast).
- Disk-galaxy bulges taper smoothly outside `1.8..3.2 R_{e,b}` so spheroidal bulge light doesn't wrap outer spiral disks in fog.
- Intrinsic early-type triaxial axis ratios $(q = b/a,\ s = c/a)$ follow **Padilla & Strauss (2008)**.

### 5.2 Exponential Disk & Vertical $\operatorname{sech}^2$ Structure

**Freeman (1970)**, **van der Kruit & Searle (1981)**, and **Kregel, van der Kruit & de Grijs (2002)**:

$$R_e \approx 1.67835\,h_R, \qquad \frac{h_R}{z_0} \sim \mathcal{N}(7.3, 1.4^2) \in [4.2, 11.5]$$

$$\rho_{\text{disk}}(R, y) \propto \exp\!\left(-\frac{R}{h_R}\right) \operatorname{sech}^2\!\left(\frac{|y|}{z_0}\right) \cdot \left[1 - \operatorname{smoothstep}(R_t - w,\ R_t + w,\ R)\right]$$

### 5.3 Logarithmic Spiral Arms & Feathery Spurs

**Lin & Shu (1964)** density-wave geometry & **Seigar et al. (2008)** pitch-angle vs. $B/T$ relation ($\psi = \operatorname{clamp}(29^\circ - 38^\circ(B/T) + \delta_\psi, 8^\circ, 34^\circ)$):

$$\phi(R, \theta) = m\left(\theta - \phi_0 - \cot(\psi)\ln\frac{\max(R, R_0)}{R_0}\right) + \text{warp}_{\text{fBM}}$$

Modulated by 4-octave `RidgedFbm3` turbulence to fracture smooth wave crests into feathery spurs and filaments.

### 5.4 Triaxial Stellar Bar

**Ferrers (1877)** $n=2$ triaxial ellipsoid & **Erwin (2018)** mass-dependent bar fraction (peaking near $\log_{10} M_* \approx 9.7\text{–}10.0$):

$$\rho_{\text{bar}}(u) = 2.2\,f_{\text{bar}}\,(1 - u^2)^2 \quad (u < 1), \qquad u^2 = \left(\frac{x'}{a}\right)^2 + \left(\frac{z'}{b}\right)^2 + \left(\frac{y}{c}\right)^2$$

with $b = 0.30\,a$ and $c = 0.16\,a$.

### 5.5 Interstellar Dust Distribution

**Xilouris et al. (1999)** radiative-transfer scale ratios for disk galaxies:

$$h_{R,\text{dust}} = 1.4\,h_R, \qquad z_{0,\text{dust}} = 0.5\,z_0$$

Modulated by trailing spiral shock compression and 4-octave `RidgedFbm3` fractures so dust forms wispy dark veins.

### 5.6 Puffy 3D Triaxial Clumpy Irregulars (`Irregular (Irr)`)

**Roychowdhury et al. (2010, 2013)**, **Sánchez-Janssen, Méndez-Abreu & Aguerri (2010)**, **Elmegreen et al. (2007)**, and **Hunter & Elmegreen (2004)**:

- Intrinsic triaxial ratios (no thin disk): $q \in [0.56, 0.96]$, $s \in [0.42, 0.84]$ with $s \le q$, $B/T = 0$, $n \in [0.60, 1.45]$.
- Evaluated in a randomly oriented local triaxial frame (`Orientation` applied directly to the `FogVolume` node) with 3D domain warping on all three axes $(x, y, z)$, a cored low-$n$ Sérsic envelope, and an off-center secondary asymmetric lobe.
- `26` (irregular) / `24` (spiral) giant H II / OB star-forming clumps distributed across the full 3D triaxial ellipsoid (with every third irregular knot biased toward the secondary lobe) and modulated by high-frequency `RidgedFbm3` turbulence so complexes look ragged rather than spherical.
- 3D patchy dust scaled to the puffy body (`dustScaleHeightKpc = 0.85 * s * R_e`).

---

## 6. Local Stellar Population Gradients & Radiative Transfer

**Source files**: [`src/GalaxyView/GalaxyVolumeGenerator.cs`](../src/GalaxyView/GalaxyVolumeGenerator.cs), [`src/shaders/galaxy_volume.gdshader`](../src/shaders/galaxy_volume.gdshader)

| Mechanism | Astrophysical Basis | Implementation |
| --- | --- | --- |
| Radial disk age/color gradient | **de Jong (1996)**; **González Delgado et al. (2015)** (inside-out growth) | `radBlue = SmoothStep(0.35 h_R, 2.8 h_R, rCyl)` transitions `InterArm` → `YoungDisk`. |
| Early-type / bulge radial metallicity gradient | **Wu et al. (2005)**; **La Barbera et al. (2012)** | `uGrad = SmoothStep(0.35, 2.2, bulgeU)` + 3D `popPatch` transitions metal-rich `CoreOld` → metal-poor `OuterHalo`. |
| Azimuthal spiral-arm age sequence | **Roberts (1969)**; **Martínez-García et al. (2009)** | Warm G/K inter-arm disk vs. cool A/F/B spiral crests, O/B associations, trailing dust shocks, and H$\alpha$ knots. |
| Vertical thin/thick disk gradient | **Gilmore & Reid (1983)**; **Yoachim & Dalcanton (2006)** | `thickWarm = SmoothStep(0.55 z_0, 2.2 z_0, |y|)` warms thick-disk stars and suppresses `rhoArmSF` vertically. |
| Per-knot & irregular 3D population diversity | **Elmegreen et al. (2007)**; **Hunter & Elmegreen (2004)** | Mixes H II rose-pink nebulae `(1.00, 0.44, 0.62)`, hot O/B blue clusters `(0.52, 0.74, 1.00)`, and older warm clusters; independent 3D `popFbm` patches in irregulars. |
| Selective RGB dust reddening | **Cardelli, Clayton & Mathis (1989)** ($R_V = 3.1$, $A_B > A_V > A_R$) | $T_R = e^{-0.82\tau}$, $T_G = e^{-1.15\tau}$, $T_B = e^{-1.62\tau}$. |
| Optically-thin starlight vs. opaque dust | Physical ISM radiative transfer | Texture `RGB` stores gamma-2.2 emission (`star_density_scale = 0.08`); `A` stores gamma-2.2 dust optical depth (`dust_density_scale = 2.6`, fixed scale `rawDust / 1.8`). |
| Outer space-gas halo roll-off | Low-density CGM/halo gas ratio | `halo_atten = mix(halo_floor, 1.0, smoothstep(0.0, halo_knee, star_lum))` (`halo_knee = 0.14`, `halo_floor = 0.04`). |
| Tonemapping | HDR astrophotography core compression | Godot ACES Filmic (`TonemapWhite = 6.0`, `GlowBloom = 0.0`, `GlowHdrThreshold = 1.15`). |

---

## 7. Stellar Evolution, IMF, Chemical Enrichment & ISM Celestial Objects

**Source files**: [`src/GalaxyView/StellarEvolutionModel.cs`](../src/GalaxyView/StellarEvolutionModel.cs), [`src/GalaxyView/GalacticIsmModel.cs`](../src/GalaxyView/GalacticIsmModel.cs), [`src/GalaxyView/GalaxyStarChunkManager.cs`](../src/GalaxyView/GalaxyStarChunkManager.cs)

### 7.1 Dust-Temperature & Metallicity-Modulated Initial Mass Function (IMF)

Baseline **Kroupa (2001)** broken power-law IMF ($\alpha_0 = 0.3$ for $0.02\text{–}0.08\,M_\odot$, $\alpha_1 = 1.3$ for $0.08\text{–}m_c$, $\alpha_2 = 2.3$ for $m_c\text{–}100\,M_\odot$), sampled analytically via exact piecewise inverse CDF. The characteristic turnover mass $m_c$ shifts with local birth dust temperature $T_{\text{dust}}$ and metallicity $Z$ (**Larson 2005**; **Bate 2009**; **Jermyn, Steinhardt & Tout 2018**):

$$m_c(T_{\text{dust}}, Z) = 0.50\,M_\odot \cdot \operatorname{clamp}\!\left(\left(\frac{T_{\text{dust}}}{18.0\ \text{K}}\right)^{1.7}\left(\frac{\max(Z, 10^{-4})}{0.02}\right)^{-0.12},\ 0.25,\ 4.5\right)$$

### 7.2 Zero-Age Main Sequence (ZAMS) Luminosity & Radius

**Tout, Pols, Eggleton & Han (1996)** (*MNRAS* 281, 257, Eqs. 1–2, Tables 1–2), exact solar-metallicity ($Z_\odot = 0.02$) rational polynomials paired with smooth Pols/Tout metallicity scaling across $Z \in [10^{-4}, 0.03]$:

$$L_{\text{ZAMS}}(M) = \frac{0.39704170\,M^{5.5} + 8.52762600\,M^{11}}{0.00025546 + M^{3} + 5.43288900\,M^{5} + 5.56357900\,M^{7} + 0.78866060\,M^{8} + 0.00586685\,M^{9.5}}$$

$$R_{\text{ZAMS}}(M) = \frac{1.71535900\,M^{2.5} + 6.59778800\,M^{6.5} + 10.08855000\,M^{11} + 1.01249500\,M^{19} + 0.07490166\,M^{19.5}}{0.01077422 + 3.08223400\,M^{2} + 17.84778000\,M^{8.5} + M^{18.5} + 0.00022582\,M^{19.5}}$$

Low-metallicity stars experience reduced opacity and are hotter/brighter and slightly more compact at fixed mass ($\zeta = \log_{10}(Z / 0.02)$).

### 7.3 Evolutionary Lifetimes, Branches & Compact Remnants

**Hurley, Pols & Tout (2000)** (*MNRAS* 315, 543 — SSE) phase structure and lifetimes:

- **Pre-MS Protostar**: Kelvin–Helmholtz contraction timescale $t_{\text{KH}} \approx 0.031\,M^2 / (R_{\text{ZAMS}} L_{\text{ZAMS}})\ \text{Gyr}$ (**Hayashi 1961**; **Stahler & Palla 2004**).
- **Brown Dwarf ($M < 0.08\,M_\odot$)**: Cooling track $L \propto (M / 0.05)^{2.64}\,t^{-1.30}$, $R \approx 0.095\,R_\odot$ (**Burrows et al. 2001**).
- **Main-Sequence Lifetime ($t_{\text{MS}}$)**: Derived directly from the Tout et al. (1996) nuclear fuel-burning timescale $t_{\text{MS}} = 10.0\,(M / L_{\text{ZAMS}}(M, Z))\,L_{\text{ZAMS}}(1, 0.02)\,f_{\text{core}}(M)\ \text{Gyr}$ with convective core growth $f_{\text{core}}(M) = 1 + 1.85\,(1 - e^{-(\max(M-1.1,0)/10)^{0.72}})$, anchored to $10.0\text{ Gyr}$ at $(1\,M_\odot, 0.02)$, matching **Hurley, Pols & Tout (2000)** SSE across $0.1\text{–}100\,M_\odot$ (Eddington floor $2.8\text{ Myr}$; naturally shorter at low $Z$).
- **Evolved Phases**: `Subgiant` (Hertzsprung Gap), `RedGiant` (RGB with **Reimers 1975** wind mass loss), `CoreHeliumBurning` (HB / Red Clump), `AsymptoticGiant` (AGB / TP-AGB), and `Supergiant` ($M_0 \ge 8\,M_\odot$, BSG → YSG → RSG).
- **White Dwarf ($M_0 < 8\,M_\odot$)**:
  - **Cummings et al. (2018)** (*ApJ* 866, 21) piecewise-linear IFMR:
    $$M_{\text{WD}} = \begin{cases} 0.080\,M_0 + 0.489 & M_0 \le 2.85 \\ 0.187\,M_0 + 0.184 & 2.85 < M_0 \le 3.60 \\ 0.107\,M_0 + 0.471 & M_0 > 3.60 \end{cases}$$
  - **Mestel (1952) / Hurley, Pols & Tout (2000) Eq. (90)** cooling:
    $$L_{\text{WD}} = 635\,M_{\text{WD}}\,Z^{0.4}\,\bigl[A\,(t_{\text{cool,Myr}} + 0.1)\bigr]^{-1.4} \qquad (A = 15\ \text{C/O},\ 17\ \text{O/Ne})$$
  - **Nauenberg (1972) / Tout et al. (1997) / Hurley et al. (2000) Eq. (91)** degenerate radius ($M_{\text{Ch}} = 1.44\,M_\odot$):
    $$R_{\text{WD}} = \max\!\left(1.4\times 10^{-5},\ 0.0115\sqrt{\left(\frac{M_{\text{Ch}}}{M_{\text{WD}}}\right)^{2/3} - \left(\frac{M_{\text{WD}}}{M_{\text{Ch}}}\right)^{2/3}}\right) R_\odot$$
- **Neutron Star ($8 \le M_0 / M_\odot < 20$)**: **Fryer et al. (2012)** delayed core-collapse mass $M_{\text{NS}} \in [1.25, 2.05]\,M_\odot$, $R_{\text{NS}} = 11\text{ km}$, **Yakovlev & Pethick (2004)** thermal cooling.
- **Black Hole ($M_0 \ge 20\,M_\odot$)**: **Fryer et al. (2012)** metallicity-dependent fallback/direct-collapse mass (retaining more mass at low $Z$), Schwarzschild radius $R_s = 2GM/c^2$.
- **Observables**: Stefan–Boltzmann $T_{\text{eff}} = 5778\,(L / R^2)^{1/4}\ \text{K}$, $\log g = \log_{10}(M / R^2) + 4.4377$, **Pecaut & Mamajek (2013)**-calibrated bolometric correction $BC_V$ → $M_V$, Morgan–Keenan spectral classification, and **Harre & Heller (2021)** (*Astronomy & Computing* 35, 100456) spectral chromaticity lookup (with **Burrows et al. 2001** L/T/Y brown dwarf stops). `StarStats.Color` remains in sRGB for 2D UI (`StarDiagramsControl`), while 3D `MultiMesh` instance colors are converted via the exact **IEC 61966-2-1** sRGB→linear transfer function. Visual brightness in `galaxy_star.gdshader` uses the real **Pogson (1856)** apparent visual magnitude $m_V = M_V + 5\log_{10}(d_{\text{pc}} / 10)$ passed via `INSTANCE_CUSTOM.g`, mapped to HDR radiance through a **Stevens (1957)** power-law perceptual response $I(m_V) = 10^{-0.4\,\gamma\,(m_V - M_{V,\odot})}$ ($\gamma = 0.34$, $M_{V,\odot} = 4.83$) with radiance-gated core white-shift so faint dwarfs remain dim pure-hue pinpoints and bright giants/supergiants blaze with colored bloom.
- **Rotation & Angular Momentum**:
  - Every non-BH object has an isotropic 3D spin axis, moment-of-inertia factor $k^2$, period $P$, equatorial speed $v_{\text{rot}} \le 0.85\sqrt{GM/R}$, angular momentum $J = k^2 M R^2 \Omega$ (CGS $\text{g cm}^2\text{ s}^{-1}$), and dimensionless spin $a_* = cJ / (GM^2)$.
  - Regimes: pre-MS disk locking (**Bouvier et al. 2014**), brown dwarfs (**Zapatero Osorio et al. 2006**), MS magnetic braking below the **Kraft (1967)** break (**Skumanich 1972**; **Barnes 2007**; calibrated to $P_\odot \approx 25.4\text{ d}$), fast radiative MS stars (**Royer et al. 2007**), giants (**Mosser et al. 2012**), white dwarfs (**Hermes et al. 2017**; $k^2 = 0.19$), neutron stars/pulsars with magnetic dipole spindown $P(t) = \sqrt{P_0^2 + 2\alpha B^2 t}$ (**Lattimer & Schutz 2005** $k^2 = 0.38$; **Faucher-Giguère & Kaspi 2006**), and stellar BHs with exact Kerr $J = a_* G M^2 / c$ (**Fuller & Ma 2019**).
- **Bulk Composition ($X/Y/Z$), Density, Escape Velocity & Habitable Zone**:
  - Primordial helium $Y_p = 0.247$ (**Planck Collaboration 2020**) with galactic enrichment $\Delta Y / \Delta Z = 2.0$ (**Peimbert et al. 2007**), $X + Y + Z = 1$; state-dependent interior cutaways for MS, RGB/HB/AGB, supergiants, WDs, NSs, and Kerr BHs.
  - Mean density $\bar{\rho} = M / (\frac{4}{3}\pi R^3)$, escape velocity $v_{\text{esc}} = \sqrt{2GM/R}$ ($c$ for BHs), and conservative habitable zone (**Kopparapu et al. 2013**, *ApJ* 765, 131 Eqs. 2–3) rendered alongside the live H-R diagram (`StarDiagramsControl.cs`).
- **Full Past-and-Future H-R Evolutionary Tracks** ([`HrEvolutionTracks.cs`](../src/GalaxyView/HrEvolutionTracks.cs)):
  - Graphs each star's complete trajectory from Pre-MS through MS, Subgiant, RGB, CHeB/Blue Loop, AGB, and either Post-AGB CSPN → White Dwarf cooling ($M_0 < 8\,M_\odot$) or BSG/YSG/RSG/Wolf–Rayet → Core-Collapse SN ($M_0 \ge 8\,M_\odot$), split cleanly at the current state into **solid past** and **dashed future** curves.
  - Interpolates aligned Equivalent Evolutionary Point (EEP) grids in $\log_{10} M_0$ via Catmull–Rom splines from **MIST v1.2** (**Choi et al. 2016**, *ApJ* 823, 102; **Dotter 2016**, *ApJS* 222, 8), **Miller Bertolami (2016)** (post-AGB/CSPN & WD), **Laughlin, Bodenheimer & Adams (1997)** (very low-mass blue dwarfs), and **Burrows et al. (2001)** (brown dwarf cooling), shifted for metallicity using **Pols et al. (1998)**.

### 7.4 Real Physical Nebulae & Local ISM Density Weighting

| Nebula Type | Model / Scaling Relation | Reference(s) |
| --- | --- | --- |
| Emission Nebulae (H II) | Ionized Strömgren clouds aligned to spiral arms/knots ($2\text{–}20\text{ Myr}$, high $U$, elevated $T_{\text{dust}}$) | **Strömgren (1939)**; **Kennicutt & Evans (2012)** |
| Dark Molecular Nebulae | Cold dusty molecular clouds: $M \propto R^2$ ($\Sigma \approx 100\,M_\odot\text{ pc}^{-2}$), $dN/dM \propto M^{-1.6}$, dust-shielded $T_{\text{dust}} \in [9, 18]\ \text{K}$ | **Larson (1981)**; **Sanders et al. (1985)** |
| Reflection Nebulae | Dust-scattered blue clouds illuminated by nearby B-type stars | **Draine (2003)** |
| Planetary Nebulae | Ionized teal-emerald shells around young white dwarfs | **Frew (2008)**; **Badenes et al. (2015)** |
| Supernova Remnants | Expanding Sedov–Taylor shock shells ($10\text{–}90\text{ kyr}$), local $[\text{Fe/H}]$ & $[\alpha/\text{Fe}]$ enrichment + heating | **Taylor (1950)**; **Sedov (1959)**; **Cioffi et al. (1988)** |

### 7.5 Two-Process Chemical Enrichment & Dust Equilibrium Temperature

- **Chemical Enrichment** (**Matteucci & François 1989**; **Chiappini et al. 1997**; **Nomoto et al. 2013**; **Bensby et al. 2014**; **Weinberg, Andrews & Freudenburg 2017**; **Krumholz & Ting 2018**):
  - Combines radial metallicity gradient ($\sim -0.048\text{ dex kpc}^{-1}$ in disks), vertical thin/thick disk offset ($-0.18\text{ dex}$), monotonic cosmic-time ISM enrichment ($\propto 0.45\log_{10} t_{\text{cosmic}}$), delayed Type Ia Fe knee ($\tau_{\text{Ia}} = 1.0\text{ Gyr}$) setting $[\alpha/\text{Fe}]$, and Gaussian turbulent self-enrichment around nearby SNRs and emission nebulae.
- **ISRF & Dust Equilibrium Temperature** (**Mathis, Mezger & Panagia 1983**; **Draine 2003**; **Draine & Li 2007**; **Fixsen 2009**):
  $$T_{\text{dust}} = \max\!\left(2.725(1 + z_{\text{birth}}),\ 18.0\,f_{\text{shield}}\,U^{1/(4+\beta)}\left(\frac{Z}{Z_\odot}\right)^{-0.08}\right)\ \text{K} \qquad (\beta = 2 \Rightarrow U^{1/6})$$
  with dark molecular nebula dust shielding ($f_{\text{shield}} = 0.68$) and CMB floor at birth redshift $z_{\text{birth}}$.
- **1:1 Mass-Conserving Star Placement & Star Formation History (SFH)** (**Prugniel & Simien 1997**; **Freeman 1970**; **Madau & Dickinson 2014**):
  - Physical stellar mass density is normalized exactly to the galaxy's stellar mass via $\rho_\star(x, y, z) = M_\star \, w(x, y, z) / I_\rho$, where $w = \rho_{\text{struct}} + \rho_{\text{neb}}$ matches the deprojected 3D Sérsic bulge/elliptical, Freeman/$\operatorname{sech}^2$ disk with spiral-arm contrast, Ferrers bar, triaxial irregular main+lobe envelopes (aligned to `BoundsCenterKpc`), and nebula Gaussian boosts. $I_\rho$ is computed once via 2-level deterministic 3D midpoint quadrature (`40 × 28 × 40` outer cells with `3 × 3 × 3` central refinement) plus exact analytic truncated 3D Gaussian integrals ($r \le 3\sigma$) for nebulae, ensuring $\iiint_\Omega \rho_\star\,dV = M_\star$.
  - Each streamed chunk integrates its local mass target $M_{\text{chunk}}$ over 8 octant midpoints and accumulates surviving stars & remnants (`CurrentMassSolar`, including brown dwarfs) from the pure **Kroupa (2001)** IMF using unbiased boundary acceptance so $E[\sum M_{\text{curr}}] = M_{\text{chunk}}$ across the entire galaxy.
  - Stars stream inside a very low fixed parsec-scale local bubble per galaxy anchored to peak core density ($M_{\text{core,chunk}} = 110\,M_\odot$, $L \in [0.5, 64]\ \text{pc}$, `RenderDistance = 2` chunks) with spherical view-space distance fade in `galaxy_star.gdshader`, preserving genuine core-to-outer visual star density contrast.
  - Non-nebular birth ages follow morphology-dependent SFHs: continuous mildly declining thin-disk SFH ($t \propto u^{0.85}$), recent bursts in spiral arms and star-forming irregulars ($\le 250\text{–}280\text{ Myr}$), and early-burst Gaussians in thick disks, bulges, and ellipticals.

### 7.6 Central Supermassive Black Hole (SMBH)

**Source files**: [`src/GalaxyView/SupermassiveBlackHole.cs`](../src/GalaxyView/SupermassiveBlackHole.cs), [`src/shaders/galaxy_smbh.gdshader`](../src/shaders/galaxy_smbh.gdshader)

- **Mass Scaling**:
  - Classical bulge / elliptical ($B/T \ge 0.08$, non-irregular) — **Kormendy & Ho (2013)** Eq. (10):
    $$M_{\text{BH}} = 0.49 \times 10^9\,M_\odot \left(\frac{M_{\text{bulge}}}{10^{11}\,M_\odot}\right)^{1.16} f_{\text{pseudo}} \cdot 10^{\mathcal{N}(0, 0.28)}$$
  - Bulgeless / irregular — **Reines & Volonteri (2015)** Eq. (4):
    $$\log_{10}(M_{\text{BH}}/M_\odot) = 7.45 + 1.05 \log_{10}\!\left(\frac{M_\star}{10^{11}\,M_\odot}\right) + \mathcal{N}(0, 0.35)$$
  - Clamped to $[10^3,\ 6.6 \times 10^{10}]\,M_\odot$ (**King 2016** viscous accretion upper limit).
- **Kerr Geometry & Shadow** (**Thorne 1974**; **Bardeen, Press & Teukolsky 1972**; **Novikov & Thorne 1973**; **EHT Collaboration 2019**):
  - Dimensionless spin $a_* \le 0.998$, exact Kerr angular momentum $J = a_* G M_{\text{BH}}^2 / c$, Schwarzschild radius $R_s = 2.95325\,(M_{\text{BH}}/M_\odot)\ \text{km}$, outer event horizon $r_+ = r_g(1 + \sqrt{1 - a_*^2})$, shadow radius $R_{\text{sh}} = \sqrt{27}\,r_g$, exact prograde $R_{\text{ISCO}}(a_*)$ (Eq. 2.21), and radiative efficiency $\eta(a_*) = 1 - \sqrt{1 - 2/(3\,R_{\text{ISCO}}/r_g)}$.
- **Accretion & Sphere of Influence** (**Shakura & Sunyaev 1973**; **Narayan & Yi 1995**; **Ho 2008**; **Blandford & Znajek 1977**; **Peebles 1972**):
  - $L_{\text{Edd}} = 1.257 \times 10^{38}\,(M_{\text{BH}}/M_\odot)\ \text{erg s}^{-1}$, SFR-modulated Eddington ratio $\lambda_{\text{Edd}}$ across Quiescent ADAF, LINER, Seyfert, and Luminous Quasar regimes, peak inner disk temperature $T_{\text{peak}} = 0.488\,[3 G M_{\text{BH}} \dot{M}/(8\pi \sigma_{\text{SB}} R_{\text{ISCO}}^3)]^{1/4}$, optional spin-powered Blandford–Znajek relativistic jets ($a_* > 0.72$), and sphere of influence $R_{\text{infl}} = G M_{\text{BH}} / \sigma_\star^2$ using the Kormendy & Ho (2013) $M_{\text{BH}}\text{–}\sigma$ relation.

---

## 8. Deterministic Hashing & Nomenclature

**Source files**: [`src/UI/Utils/DeterministicHash.cs`](../src/UI/Utils/DeterministicHash.cs), [`src/UI/Utils/CelestialNameGenerator.cs`](../src/UI/Utils/CelestialNameGenerator.cs)

- **SplitMix64** (**Steele, Lea & Flood 2014**): 64-bit avalanche mixer with Weyl increment `0x9E3779B97F4A7C15` and multipliers `0xBF58476D1CE4E5B9`, `0x94D049BB133111EB` for platform-independent hashing and independent PRNG streams.
- **FNV-1a (64-bit)**: Offset basis `0xCBF29CE484222325`, prime `0x100000001B3`, avalanche-mixed via SplitMix64 for string hashing.
- **Celestial Nomenclature**: Blends Greco-Latin binomial/genitive forms, Bayer Greek designations, and classical Arabic (`al-`/`el-`) IAU star-name phonotactics with grammatical gender agreement and forbidden-substring filtering.

---

## 9. Master Bibliography

| Reference | Domain | Code Location(s) |
| --- | --- | --- |
| **Badenes et al. (2015)**, *ApJ* 807, 179 | Planetary nebula rates & lifespans | `GalacticIsmModel.cs` |
| **Ballesteros (2012)**, *Europhysics Letters* 97, 34008 | $B-V \to T_{\text{eff}}$ relation | `Galaxy.cs` |
| **Bardeen, Press & Teukolsky (1972)**, *ApJ* 178, 347 | Kerr metric $R_{\text{ISCO}}(a_*)$ (Eq. 2.21) | `SupermassiveBlackHole.cs` |
| **Barnes (2007)**, *ApJ* 669, 1167 | Gyrochronology / Skumanich rotation-age braking | `StellarEvolutionModel.cs` |
| **Bate (2009)**, *MNRAS* 392, 1363 | Radiation feedback & metallicity impact on IMF | `StellarEvolutionModel.cs` |
| **Bensby et al. (2014)**, *A&A* 562, A71 | Thin/thick disk $[\alpha/\text{Fe}]$–$[\text{Fe/H}]$ separation | `GalacticIsmModel.cs` |
| **Blandford & Znajek (1977)**, *MNRAS* 179, 433 | Spin-powered relativistic AGN jets | `SupermassiveBlackHole.cs`, `galaxy_smbh.gdshader` |
| **Bouvier et al. (2014)**, *Protostars and Planets VI* | Pre-MS disk-locked protostar rotation | `StellarEvolutionModel.cs` |
| **Burrows et al. (2001)**, *Rev. Mod. Phys.* 73, 719 | Brown dwarf cooling tracks | `StellarEvolutionModel.cs` |
| **Cardelli, Clayton & Mathis (1989)**, *ApJ* 345, 245 | Wavelength-dependent dust extinction ($R_V=3.1$) | `GalaxyVolumeGenerator.cs` |
| **Chiappini et al. (1997)**, *ApJ* 477, 765 | Two-infall galactic chemical evolution | `GalacticIsmModel.cs` |
| **Choi et al. (2016)**, *ApJ* 823, 102 | MIST v1.2 stellar evolution EEP tracks | `HrEvolutionTracks.cs` |
| **Cioffi et al. (1988)**, *ApJ* 334, 252 | Radiative supernova remnant expansion | `GalacticIsmModel.cs` |
| **Cummings et al. (2018)**, *ApJ* 866, 21 | Piecewise-linear white dwarf IFMR | `StellarEvolutionModel.cs` |
| **de Jong (1996)**, *A&A* 313, 377 | Radial color gradients in spiral disks | `GalaxyVolumeGenerator.cs` |
| **Dotter (2016)**, *ApJS* 222, 8 | Equivalent Evolutionary Point (EEP) track framework | `HrEvolutionTracks.cs` |
| **Draine (2003)**, *ARA&A* 41, 241 | Interstellar dust grains & reflection nebulae | `GalacticIsmModel.cs` |
| **Draine & Li (2007)**, *ApJ* 657, 810 | Dust temperature scaling with ISRF $U$ | `GalacticIsmModel.cs` |
| **Dressler (1980)**, *ApJ* 236, 351 | Morphology–density relation | `Galaxy.cs` |
| **Elmegreen et al. (2007)**, *ApJ* 658, 763 | Clumpy irregular galaxies & giant H II knots | `Galaxy.cs`, `GalaxyVolumeGenerator.cs` |
| **Erwin (2018)**, *MNRAS* 474, 5372 | Mass-dependent galactic bar fraction | `Galaxy.cs` |
| **Event Horizon Telescope Collaboration (2019)**, *ApJL* 875, L1 | Black-hole shadow radius $\sqrt{27}\,r_g$ | `SupermassiveBlackHole.cs`, `galaxy_smbh.gdshader` |
| **Evrard et al. (2008)**, *ApJ* 672, 122 | Virial $\sigma_v$–$M_{200}$ scaling relation | `GalaxyCluster.cs` |
| **Faucher-Giguère & Kaspi (2006)**, *ApJ* 643, 332 | Pulsar birth periods, $B$-fields & dipole spindown | `StellarEvolutionModel.cs` |
| **Ferrers (1877)**, *Quart. J. Pure Appl. Math.* 14, 1 | Triaxial $n=2$ bar density profile | `Galaxy.cs`, `GalaxyVolumeGenerator.cs` |
| **Fixsen (2009)**, *ApJ* 707, 916 | CMB temperature $T_0 = 2.725\text{ K}$ | `GalacticIsmModel.cs` |
| **Freeman (1970)**, *ApJ* 160, 811 | Exponential galactic disks ($R_e = 1.67835\,h_R$) | `Galaxy.cs`, `GalaxyVolumeGenerator.cs` |
| **Frew (2008)**, PhD Thesis, Macquarie Univ. | Planetary nebula radii & population | `GalacticIsmModel.cs` |
| **Fryer et al. (2012)**, *ApJ* 749, 91 | Core-collapse NS/BH remnant masses | `StellarEvolutionModel.cs` |
| **Fuller & Ma (2019)**, *ApJL* 881, L1 | Low natal spins of stellar-mass black holes | `StellarEvolutionModel.cs` |
| **Gallazzi et al. (2005)**, *MNRAS* 362, 41 | Stellar mass–metallicity relation | `Galaxy.cs` |
| **Gilmore & Reid (1983)**, *MNRAS* 202, 1025 | Thin/thick disk decomposition | `GalaxyVolumeGenerator.cs` |
| **González Delgado et al. (2015)**, *A&A* 581, A103 | Inside-out disk age & metallicity gradients | `GalaxyVolumeGenerator.cs` |
| **Harre & Heller (2021)**, *A&C* 35, 100456 | Spectral-class blackbody/empirical sRGB chromaticities | `StellarEvolutionModel.cs` |
| **Hayashi (1961)**, *PASJ* 13, 450 | Pre-MS Hayashi contraction track | `StellarEvolutionModel.cs` |
| **Hermes et al. (2017)**, *ApJS* 232, 23 | White dwarf rotation period distribution | `StellarEvolutionModel.cs` |
| **Ho (2008)**, *ARA&A* 46, 475 | Low-luminosity AGN (LINER) accretion regimes | `SupermassiveBlackHole.cs` |
| **Hunter & Elmegreen (2004)**, *AJ* 128, 2170 | Irregular galaxy star-forming structure | `GalaxyVolumeGenerator.cs` |
| **Hurley, Pols & Tout (2000)**, *MNRAS* 315, 543 | SSE lifetimes, evolution phases, WD cooling & radius | `StellarEvolutionModel.cs` |
| **IAU 2012 Res. B2 / IAU 2015 Res. B3** | Exact AU, nominal $R_\oplus, R_\odot, M_\odot, L_\odot$, pc | `AstronomicalUnits.cs` |
| **Jermyn, Steinhardt & Tout (2018)**, *MNRAS* 480, 4265 | Temperature-dependent IMF scaling | `StellarEvolutionModel.cs` |
| **Kennicutt & Evans (2012)**, *ARA&A* 50, 531 | Ionized H II emission nebulae | `GalacticIsmModel.cs` |
| **King (2016)**, *MNRAS* 456, L109 | Viscous accretion upper mass limit ($6.6\times 10^{10}\,M_\odot$) | `SupermassiveBlackHole.cs` |
| **Kormendy & Ho (2013)**, *ARA&A* 51, 511 | $M_{\text{BH}}\text{–}M_{\text{bulge}}$ & $M_{\text{BH}}\text{–}\sigma$ scaling relations | `SupermassiveBlackHole.cs` |
| **Kopparapu et al. (2013)**, *ApJ* 765, 131 | Conservative habitable zone fluxes (Eqs. 2–3) | `StellarEvolutionModel.cs` |
| **Kraft (1967)**, *ApJ* 150, 551 | Main-sequence rotational velocity break ($1.3\,M_\odot$) | `StellarEvolutionModel.cs` |
| **Kregel, van der Kruit & de Grijs (2002)**, *MNRAS* 334, 646 | Disk flattening $h_R / z_0$ | `Galaxy.cs` |
| **Kroupa (2001)**, *MNRAS* 322, 231 | Broken power-law stellar IMF | `StellarEvolutionModel.cs` |
| **Krumholz & Ting (2018)**, *MNRAS* 475, 2236 | Turbulent mixing of SN chemical enrichment | `GalacticIsmModel.cs` |
| **La Barbera et al. (2012)**, *MNRAS* 426, 2300 | Early-type radial metallicity gradients | `GalaxyVolumeGenerator.cs` |
| **Larson (1981)**, *MNRAS* 194, 809 | Dark molecular nebula mass–radius relation ($M \propto R^2$) | `GalacticIsmModel.cs` |
| **Larson (2005)**, *MNRAS* 359, 211 | Dust temperature / Jeans mass & IMF peak | `StellarEvolutionModel.cs` |
| **Lattimer & Schutz (2005)**, *ApJ* 629, 979 | Neutron star moment of inertia ($k^2 \approx 0.38$) | `StellarEvolutionModel.cs` |
| **Laughlin, Bodenheimer & Adams (1997)**, *ApJ* 482, 420 | Very low-mass blue dwarf evolutionary track | `HrEvolutionTracks.cs` |
| **Lima Neto, Gerbal & Márquez (1999)**, *MNRAS* 309, 481 | Deprojected 3D Sérsic exponent $p_n$ | `Galaxy.cs`, `GalaxyVolumeGenerator.cs` |
| **Lin & Shu (1964)**, *ApJ* 140, 646 | Logarithmic spiral density-wave geometry | `Galaxy.cs`, `GalaxyVolumeGenerator.cs` |
| **Madau & Dickinson (2014)**, *ARA&A* 52, 415 | Cosmic & galactic star formation history (SFH) | `GalaxyStarChunkManager.cs` |
| **Martínez-García et al. (2009)**, *ApJ* 694, 512 | Azimuthal spiral-arm color/age sequence | `GalaxyVolumeGenerator.cs` |
| **Mathis, Mezger & Panagia (1983)**, *A&A* 128, 212 | Local interstellar radiation field (ISRF) | `GalacticIsmModel.cs` |
| **Matteucci & François (1989)**, *MNRAS* 239, 885 | Delayed SN Ia iron enrichment | `GalacticIsmModel.cs` |
| **Mestel (1952)**, *MNRAS* 112, 583 | White dwarf degenerate cooling law | `StellarEvolutionModel.cs` |
| **Miller Bertolami (2016)**, *A&A* 588, A25 | Post-AGB / CSPN hot-knee & WD cooling tracks | `HrEvolutionTracks.cs` |
| **Mosser et al. (2012)**, *A&A* 548, A10 | Red giant envelope & core rotation | `StellarEvolutionModel.cs` |
| **Narayan & Yi (1995)**, *ApJ* 452, 710 | Quiescent ADAF accretion flow | `SupermassiveBlackHole.cs` |
| **Nauenberg (1972)**, *ApJ* 175, 417 | Analytic white dwarf mass–radius relation | `StellarEvolutionModel.cs` |
| **Navarro, Frenk & White (1996, 1997)**, *ApJ* 462, 563 / 490, 493 | NFW dark-matter halo profile | `Galaxy.cs` |
| **Nomoto et al. (2013)**, *ARA&A* 51, 457 | Core-collapse SN $\alpha$-element yields | `GalacticIsmModel.cs` |
| **Novikov & Thorne (1973)**, *Black Holes* | Relativistic thin-disk radiative efficiency $\eta(a_*)$ | `SupermassiveBlackHole.cs` |
| **Padilla & Strauss (2008)**, *MNRAS* 388, 1321 | Intrinsic triaxial axis ratios $(q, s)$ | `Galaxy.cs` |
| **Pecaut & Mamajek (2013)**, *ApJS* 208, 9 | Bolometric corrections & spectral sequence | `StellarEvolutionModel.cs` |
| **Peebles (1972)**, *ApJ* 178, 371 | SMBH gravitational sphere of influence $R_{\text{infl}}$ | `SupermassiveBlackHole.cs` |
| **Peimbert et al. (2007)**, *ApJ* 666, 636 | Helium-to-metal enrichment $\Delta Y/\Delta Z \approx 2.0$ | `StellarEvolutionModel.cs` |
| **Planck Collaboration (2020)**, *A&A* 641, A6 | Primordial helium mass fraction $Y_p = 0.247$ | `StellarEvolutionModel.cs` |
| **Pogson (1856)**, *MNRAS* 17, 12 | Apparent visual magnitude distance modulus $m_V = M_V + 5\log_{10}(d_{\text{pc}}/10)$ | `galaxy_star.gdshader` |
| **Pols et al. (1998)**, *MNRAS* 298, 525 | Metallicity shift of H-R tracks ($\Delta\log T_{\text{eff}}, \Delta\log L$) | `HrEvolutionTracks.cs` |
| **Pratt et al. (2009)**, *A&A* 498, 361 | Cluster ICM $T_X$ and $L_X$ scaling relations | `GalaxyCluster.cs` |
| **Prugniel & Simien (1997)**, *A&A* 321, 111 | Sérsic $b_n$ & 3D deprojection approximation | `Galaxy.cs`, `GalaxyVolumeGenerator.cs` |
| **Reimers (1975)**, *MSRSL* 8, 369 | Red giant wind mass loss | `StellarEvolutionModel.cs` |
| **Reines & Volonteri (2015)**, *ApJ* 813, 82 | $M_{\text{BH}}\text{–}M_\star$ for bulgeless/irregular galaxies | `SupermassiveBlackHole.cs` |
| **Roberts (1969)**, *ApJ* 158, 123 | Spiral shock-triggered star formation | `GalaxyVolumeGenerator.cs` |
| **Roychowdhury et al. (2010, 2013)**, *MNRAS* 404, L60 / 436, L104 | Intrinsic thickness/triaxiality of dwarf irregulars | `Galaxy.cs`, `GalaxyVolumeGenerator.cs` |
| **Royer et al. (2007)**, *A&A* 463, 671 | Rotation velocities of A/B radiative MS stars | `StellarEvolutionModel.cs` |
| **Sánchez-Janssen, Méndez-Abreu & Aguerri (2010)**, *MNRAS* 406, L65 | Low-mass galaxy thickening | `Galaxy.cs`, `GalaxyVolumeGenerator.cs` |
| **Sanders et al. (1985)**, *ApJ* 289, 373 | Dark molecular nebula mass spectrum ($dN/dM \propto M^{-1.6}$) | `GalacticIsmModel.cs` |
| **Schechter (1976)**, *ApJ* 203, 297 | Galaxy luminosity / stellar mass function | `Galaxy.cs` |
| **Sedov (1959)** / **Taylor (1950)**, *Proc. R. Soc. A* 201, 159 | Supernova blast-wave shell dynamics | `GalacticIsmModel.cs` |
| **Seigar et al. (2008)**, *ApJ* 678, L93 | Spiral pitch angle vs. bulge-to-total ratio | `Galaxy.cs` |
| **Sérsic (1963)**, *BAAA* 6, 41 | Generalized $r^{1/n}$ intensity profile | `Galaxy.cs`, `GalaxyVolumeGenerator.cs` |
| **Shakura & Sunyaev (1973)**, *A&A* 24, 337 | Thin accretion disk temperature profile | `SupermassiveBlackHole.cs` |
| **Skumanich (1972)**, *ApJ* 171, 565 | $P \propto t^{1/2}$ magnetic braking law | `StellarEvolutionModel.cs` |
| **Stahler & Palla (2004)**, *The Formation of Stars* | Pre-MS contraction timescale | `StellarEvolutionModel.cs` |
| **Steele, Lea & Flood (2014)**, *OOPSLA '14* | SplitMix64 deterministic mixing | `DeterministicHash.cs` |
| **Stevens (1957)**, *Psychol. Rev.* 64, 153 | Power-law perceptual brightness response ($\gamma = 0.34$) | `galaxy_star.gdshader` |
| **Strömgren (1939)**, *ApJ* 89, 526 | Emission nebula (H II) ionization sphere | `GalacticIsmModel.cs` |
| **Thorne (1974)**, *ApJ* 191, 507 | Kerr spin equilibrium upper limit ($a_* = 0.998$) | `SupermassiveBlackHole.cs` |
| **Tout, Pols, Eggleton & Han (1996)**, *MNRAS* 281, 257 | ZAMS $L(M, Z)$ and $R(M, Z)$ rational fits | `StellarEvolutionModel.cs` |
| **Tout et al. (1997)**, *MNRAS* 291, 732 | Degenerate white dwarf radius adaptation | `StellarEvolutionModel.cs` |
| **van der Kruit & Searle (1981)**, *A&A* 95, 105 | Vertical $\operatorname{sech}^2(z/z_0)$ disk profile | `Galaxy.cs`, `GalaxyVolumeGenerator.cs` |
| **van der Wel et al. (2014)**, *ApJ* 788, 28 | Galaxy stellar mass–size relation | `Galaxy.cs` |
| **Weinberg, Andrews & Freudenburg (2017)**, *ApJ* 837, 183 | Analytic two-process chemical enrichment | `GalacticIsmModel.cs` |
| **Worley (1996)**, *SIGGRAPH '96* | Cellular distance basis ($F_1\text{–}F_4$) for filaments | `compute_clusters.glsl`, `compute_filament.glsl` |
| **Wu et al. (2005)**, *ApJ* 622, 244 | Optical/NIR color gradients in ellipticals | `GalaxyVolumeGenerator.cs` |
| **Xilouris et al. (1999)**, *A&A* 344, 868 | Dust disk scale length & height ratios | `Galaxy.cs`, `GalaxyVolumeGenerator.cs` |
| **Yakovlev & Pethick (2004)**, *ARA&A* 42, 169 | Neutron star cooling | `StellarEvolutionModel.cs` |
| **Yoachim & Dalcanton (2006)**, *AJ* 131, 226 | Thin vs. thick disk vertical structure | `GalaxyVolumeGenerator.cs` |
| **Zapatero Osorio et al. (2006)**, *ApJ* 647, 1405 | Rapid rotation of brown dwarfs | `StellarEvolutionModel.cs` |

---

## 10. Future Additions — Planned Astrophysical Models & Template

Use this registry to track scientific models planned for upcoming scales:

| Model / Physics Domain | Target Scale | Candidate Reference(s) | Status |
| --- | --- | --- | --- |
| Initial Mass Function (IMF) | Scale 3 / 4 | Kroupa (2001); Larson (2005); Bate (2009); Jermyn et al. (2018) | Implemented |
| Single-Star Evolution Tracks & Lifetimes | Scale 5 | Tout et al. (1996); Hurley, Pols & Tout (2000) SSE | Implemented |
| Mass–Luminosity–Radius & Spectral Class | Scale 4 / 5 | Tout et al. (1996); Pecaut & Mamajek (2013) | Implemented |
| Binary & Multiple Star Fractions | Scale 4 | Raghavan et al. (2010); Moe & Di Stefano (2017) | `[PLANNED]` |
| Compact Remnants & Initial–Final Mass Relation | Scale 5 | Cummings et al. (2018); Fryer et al. (2012); Nauenberg (1972) | Implemented |
| Real Physical Nebulae | Scale 2 / 3 | Larson (1981); Sanders et al. (1985); Strömgren (1939); Draine (2003); Frew (2008); Sedov (1959) | Implemented |
| Resolved Star Clusters (Open & Globular) | Scale 3 | Plummer (1911); King (1962); Lada & Lada (2003) | `[PLANNED]` |
| Exoplanet Architectures & Habitable Zone | Scale 4 | Kopparapu et al. (2013); Fulton et al. (2017) | Partial (HZ implemented) |
| Supernova & AGB Chemical Enrichment Yields | Scale 2 / 3 / 5 | Nomoto et al. (2013); Weinberg et al. (2017); Krumholz & Ting (2018) | Implemented |

### New Formula & Paper Entry Template

Copy and paste into the appropriate section (and add a row to **Section 8 — Master Bibliography**) whenever adding a new physical formula:

```markdown
### X.Y <Model Name>

**Source file(s)**: [`Path/To/File.cs`](../Path/To/File.cs) (`MethodName`)
**Reference**: Author et al. (Year), *Journal* Vol, Page

$$<LaTeX formula here>$$

- **Parameters & Units**: define every variable, unit, and valid clamp range.
- **Assumptions / Approximations**: document any simplifications, scatter terms, or `GenerationContext` overrides.
```
