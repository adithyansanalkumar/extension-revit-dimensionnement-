'-- AXIMA par Benoît POUSSIN

Function dpd(qv, ro, gd, pd, pr, dp, ga)
 dpd = dp
 
 bt = pd / gd
 m = bt ^ 2
 If m <= 0.1 Then
  aa = 0.05
  bb = 0.598
  cc = 0.1
  dd = 0.602
  ElseIf m <= 0.2 Then
  aa = 0.1
  bb = 0.602
  cc = 0.2
  dd = 0.615
 ElseIf m <= 0.3 Then
  aa = 0.2
  bb = 0.615
  cc = 0.3
  dd = 0.634
 ElseIf m <= 0.4 Then
  aa = 0.3
  bb = 0.634
  cc = 0.4
  dd = 0.66
 ElseIf m <= 0.5 Then
  aa = 0.4
  bb = 0.66
  cc = 0.5
  dd = 0.695
 ElseIf m <= 0.6 Then
  aa = 0.5
  bb = 0.695
  cc = 0.6
  dd = 0.74
 ElseIf m <= 0.7 Then
  aa = 0.6
  bb = 0.74
  cc = 0.7
  dd = 0.802
  Else
  End If
 alf = bb + (m - aa) / (cc - aa) * (dd - bb)
 
 m1 = ro * qv / 3600 * 4 / alf / 3.141592 / (pd * 0.001) ^ 2 / (2 * ro) ^ 0.5
 k1 = (0.41 + 0.35 * bt ^ 4) / ga / (pr + 1) / 100000#
 m2 = (1 - k1 * dpd) * (dpd) ^ 0.5
 While Abs(m2 - m1) > 1
   dpd = dpd + 5
   m2 = (1 - k1 * dpd) * (dpd) ^ 0.5
 Wend
 dpd = dpd / 10
End Function

Function lg10(x)
  lg10 = Log(x) / Log(10)
End Function

Function ns(D, v)
  ns = "> indus"
  
  If ((D <= 170) And (v <= 4.3)) Then ns = "<= indus"
'lin  If (((D > 170) And (D <= 710)) And (v <= 0.0124 * D + 2.1907)) Then ns = "<= indus"
'lin  If (((D > 710) And (D <= 2500)) And (v <= 0.00391 * D + 8.2234)) Then ns = "<= indus"
'log  If (((D > 170) And (D <= 710)) And (v <= 10.47 * lg10(D) - 19.05)) Then ns = "<= indus"
  If (((D > 170) And (D <= 360)) And (v <= 8.29 * lg10(D) - 14.18)) Then ns = "<= indus"
  If (((D > 360) And (D <= 710)) And (v <= 13.56 * lg10(D) - 27.67)) Then ns = "<= indus"
'**BP-301006 If (((D > 710) And (D <= 2500)) And (v <= 13.17 * lg10(D) - 26.75)) Then ns = "<= indus"
  If ((D > 710) And (v <= 13.17 * lg10(D) - 26.75)) Then ns = "<= indus"

  
  If ((D <= 180) And (v <= 3.6)) Then ns = "<= ISO 40"
'lin  If (((D > 180) And (D <= 760)) And (v <= 0.00931 * D + 1.9241)) Then ns = "<= ISO 40"
'lin  If (((D > 760) And (D <= 2500)) And (v <= 0.00287 * D + 6.8161)) Then ns = "<= ISO 40"
'log  If (((D > 180) And (D <= 760)) And (v <= 8.63 * lg10(D) - 15.87)) Then ns = "<= ISO 40"
  If (((D > 180) And (D <= 405)) And (v <= 6.82 * lg10(D) - 11.81)) Then ns = "<= ISO 40"
  If (((D > 405) And (D <= 760)) And (v <= 10.98 * lg10(D) - 22.62)) Then ns = "<= ISO 40"
'**BP-301006  If (((D > 760) And (D <= 2500)) And (v <= 9.67 * lg10(D) - 18.85)) Then ns = "<= ISO 40"
  If ((D > 760) And (v <= 9.67 * lg10(D) - 18.85)) Then ns = "<= ISO 40"

  
  If ((D <= 165) And (v <= 3)) Then ns = "<= ISO 30"
'lin  If (((D > 160) And (D <= 710)) And (v <= 0.00727 * D + 1.8148)) Then ns = "<= ISO 30"
'lin  If (((D > 710) And (D <= 2500)) And (v <= 0.00223 * D + 5.4134)) Then ns = "<= ISO 30"
'log  If (((D > 165) And (D <= 710)) And (v <= 6.18 * lg10(D) - 10.62)) Then ns = "<= ISO 30"
  If (((D > 165) And (D <= 400)) And (v <= 5.2 * lg10(D) - 8.53)) Then ns = "<= ISO 30"
  If (((D > 400) And (D <= 710)) And (v <= 8.03 * lg10(D) - 15.88)) Then ns = "<= ISO 30"
'**BP-301006  If (((D > 710) And (D <= 2500)) And (v <= 6.86 * lg10(D) - 12.56)) Then ns = "<= ISO 30"
  If ((D > 710) And (v <= 6.86 * lg10(D) - 12.56)) Then ns = "<= ISO 30"


End Function

Function ns_r(Q, v) ' en ISO
  If Q * v = 0 Then ns_r = 0
  If Q * v > 0 Then
    S = Q / 3600 / v
    pr = 10 + 50 * lg10(v) + 10 * lg10(S)
    P1 = pr - 5 - 26
    P2 = pr - 7 - 15.5
    P3 = pr - 10 - 8
    P4 = pr - 12 - 3
    P5 = pr - 14
    P6 = pr - 16 + 1.5
    P7 = pr - 18 + 1.5
    P8 = pr - 20
    ns_r = 10 * lg10(10 ^ (P1 / 10) + 10 ^ (P2 / 10) + 10 ^ (P3 / 10) + 10 ^ (P4 / 10) + 10 ^ (P5 / 10) + 10 ^ (P6 / 10) + 10 ^ (P7 / 10) + 10 ^ (P8 / 10)) - 4
  End If
End Function
