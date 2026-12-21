# Astrophysics Models, Papers & Formula Sources

> **Living Document**: Every physical constant, scaling relation, analytic profile, and radiative-transfer formula implemented in the codebase is indexed here alongside its source file and peer-reviewed reference. Append new formulas using the template in **Section 9** as new scales and physics modules are added.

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

## 7. Deterministic Hashing & Nomenclature

**Source files**: [`src/UI/Utils/DeterministicHash.cs`](../src/UI/Utils/DeterministicHash.cs), [`src/UI/Utils/CelestialNameGenerator.cs`](../src/UI/Utils/CelestialNameGenerator.cs)

- **SplitMix64** (**Steele, Lea & Flood 2014**): 64-bit avalanche mixer with Weyl increment `0x9E3779B97F4A7C15` and multipliers `0xBF58476D1CE4E5B9`, `0x94D049BB133111EB` for platform-independent hashing and independent PRNG streams.
- **FNV-1a (64-bit)**: Offset basis `0xCBF29CE484222325`, prime `0x100000001B3`, avalanche-mixed via SplitMix64 for string hashing.
- **Celestial Nomenclature**: Blends Greco-Latin binomial/genitive forms, Bayer Greek designations, and classical Arabic (`al-`/`el-`) IAU star-name phonotactics with grammatical gender agreement and forbidden-substring filtering.

---

## 8. Master Bibliography

| Reference | Domain | Code Location(s) |
| --- | --- | --- |
| **Ballesteros (2012)**, *Europhysics Letters* 97, 34008 | $B-V \to T_{\text{eff}}$ relation | `Galaxy.cs` |
| **Cardelli, Clayton & Mathis (1989)**, *ApJ* 345, 245 | Wavelength-dependent dust extinction ($R_V=3.1$) | `GalaxyVolumeGenerator.cs` |
| **de Jong (1996)**, *A&A* 313, 377 | Radial color gradients in spiral disks | `GalaxyVolumeGenerator.cs` |
| **Dressler (1980)**, *ApJ* 236, 351 | Morphology–density relation | `Galaxy.cs` |
| **Elmegreen et al. (2007)**, *ApJ* 658, 763 | Clumpy irregular galaxies & giant H II knots | `Galaxy.cs`, `GalaxyVolumeGenerator.cs` |
| **Erwin (2018)**, *MNRAS* 474, 5372 | Mass-dependent galactic bar fraction | `Galaxy.cs` |
| **Evrard et al. (2008)**, *ApJ* 672, 122 | Virial $\sigma_v$–$M_{200}$ scaling relation | `GalaxyCluster.cs` |
| **Ferrers (1877)**, *Quart. J. Pure Appl. Math.* 14, 1 | Triaxial $n=2$ bar density profile | `Galaxy.cs`, `GalaxyVolumeGenerator.cs` |
| **Freeman (1970)**, *ApJ* 160, 811 | Exponential galactic disks ($R_e = 1.67835\,h_R$) | `Galaxy.cs`, `GalaxyVolumeGenerator.cs` |
| **Gallazzi et al. (2005)**, *MNRAS* 362, 41 | Stellar mass–metallicity relation | `Galaxy.cs` |
| **Gilmore & Reid (1983)**, *MNRAS* 202, 1025 | Thin/thick disk decomposition | `GalaxyVolumeGenerator.cs` |
| **González Delgado et al. (2015)**, *A&A* 581, A103 | Inside-out disk age & metallicity gradients | `GalaxyVolumeGenerator.cs` |
| **Hunter & Elmegreen (2004)**, *AJ* 128, 2170 | Irregular galaxy star-forming structure | `GalaxyVolumeGenerator.cs` |
| **IAU 2012 Res. B2 / IAU 2015 Res. B3** | Exact AU, nominal $R_\oplus, R_\odot, M_\odot, L_\odot$, pc | `AstronomicalUnits.cs` |
| **Kregel, van der Kruit & de Grijs (2002)**, *MNRAS* 334, 646 | Disk flattening $h_R / z_0$ | `Galaxy.cs` |
| **La Barbera et al. (2012)**, *MNRAS* 426, 2300 | Early-type radial metallicity gradients | `GalaxyVolumeGenerator.cs` |
| **Lima Neto, Gerbal & Márquez (1999)**, *MNRAS* 309, 481 | Deprojected 3D Sérsic exponent $p_n$ | `Galaxy.cs`, `GalaxyVolumeGenerator.cs` |
| **Lin & Shu (1964)**, *ApJ* 140, 646 | Logarithmic spiral density-wave geometry | `Galaxy.cs`, `GalaxyVolumeGenerator.cs` |
| **Martínez-García et al. (2009)**, *ApJ* 694, 512 | Azimuthal spiral-arm color/age sequence | `GalaxyVolumeGenerator.cs` |
| **Navarro, Frenk & White (1996, 1997)**, *ApJ* 462, 563 / 490, 493 | NFW dark-matter halo profile | `Galaxy.cs` |
| **Padilla & Strauss (2008)**, *MNRAS* 388, 1321 | Intrinsic triaxial axis ratios $(q, s)$ | `Galaxy.cs` |
| **Pratt et al. (2009)**, *A&A* 498, 361 | Cluster ICM $T_X$ and $L_X$ scaling relations | `GalaxyCluster.cs` |
| **Prugniel & Simien (1997)**, *A&A* 321, 111 | Sérsic $b_n$ & 3D deprojection approximation | `Galaxy.cs`, `GalaxyVolumeGenerator.cs` |
| **Roberts (1969)**, *ApJ* 158, 123 | Spiral shock-triggered star formation | `GalaxyVolumeGenerator.cs` |
| **Roychowdhury et al. (2010, 2013)**, *MNRAS* 404, L60 / 436, L104 | Intrinsic thickness/triaxiality of dwarf irregulars | `Galaxy.cs`, `GalaxyVolumeGenerator.cs` |
| **Sánchez-Janssen, Méndez-Abreu & Aguerri (2010)**, *MNRAS* 406, L65 | Low-mass galaxy thickening | `Galaxy.cs`, `GalaxyVolumeGenerator.cs` |
| **Schechter (1976)**, *ApJ* 203, 297 | Galaxy luminosity / stellar mass function | `Galaxy.cs` |
| **Seigar et al. (2008)**, *ApJ* 678, L93 | Spiral pitch angle vs. bulge-to-total ratio | `Galaxy.cs` |
| **Sérsic (1963)**, *BAAA* 6, 41 | Generalized $r^{1/n}$ intensity profile | `Galaxy.cs`, `GalaxyVolumeGenerator.cs` |
| **Steele, Lea & Flood (2014)**, *OOPSLA '14* | SplitMix64 deterministic mixing | `DeterministicHash.cs` |
| **van der Kruit & Searle (1981)**, *A&A* 95, 105 | Vertical $\operatorname{sech}^2(z/z_0)$ disk profile | `Galaxy.cs`, `GalaxyVolumeGenerator.cs` |
| **van der Wel et al. (2014)**, *ApJ* 788, 28 | Galaxy stellar mass–size relation | `Galaxy.cs` |
| **Worley (1996)**, *SIGGRAPH '96* | Cellular distance basis ($F_1\text{–}F_4$) for filaments | `compute_clusters.glsl`, `compute_filament.glsl` |
| **Wu et al. (2005)**, *ApJ* 622, 244 | Optical/NIR color gradients in ellipticals | `GalaxyVolumeGenerator.cs` |
| **Xilouris et al. (1999)**, *A&A* 344, 868 | Dust disk scale length & height ratios | `Galaxy.cs`, `GalaxyVolumeGenerator.cs` |
| **Yoachim & Dalcanton (2006)**, *AJ* 131, 226 | Thin vs. thick disk vertical structure | `GalaxyVolumeGenerator.cs` |

---

## 9. Future Additions — Planned Astrophysical Models & Template

Use this registry to track scientific models planned for upcoming scales:

| Model / Physics Domain | Target Scale | Candidate Reference(s) | Status |
| --- | --- | --- | --- |
| Initial Mass Function (IMF) | Scale 3 / 4 | Kroupa (2001); Chabrier (2003) | `[PLANNED]` |
| Single-Star Evolution Tracks & Lifetimes | Scale 5 | Hurley, Pols & Tout (2000) SSE; Choi et al. (2016) MIST | `[PLANNED]` |
| Mass–Luminosity–Radius & Spectral Class | Scale 4 / 5 | Eker et al. (2018); Pecaut & Mamajek (2013) | `[PLANNED]` |
| Binary & Multiple Star Fractions | Scale 4 | Raghavan et al. (2010); Moe & Di Stefano (2017) | `[PLANNED]` |
| Compact Remnants & Initial–Final Mass Relation | Scale 5 | Cummings et al. (2018); Fryer et al. (2012) | `[PLANNED]` |
| Star Clusters & Giant Molecular Clouds | Scale 3 | Plummer (1911); King (1962); Larson (1981) | `[PLANNED]` |
| Exoplanet Architectures & Habitable Zone | Scale 4 | Kopparapu et al. (2013); Fulton et al. (2017) | `[PLANNED]` |
| Supernova & AGB Chemical Enrichment Yields | Scale 2 / 3 / 5 | Nomoto et al. (2013); Karakas (2010) | `[PLANNED]` |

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
