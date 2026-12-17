Sub Calc_Objectif_NS()
    
    '-ActiveSheet.Unprotect
    ligne = ActiveCell.Row
    type_gaine = Cells(ligne, 2).Value
    Q = Cells(ligne, 3).Value
    b = Cells(ligne, 6).Value
    Pi = 3.1415926
    ns_obj = Cells(10, 11).Value
    If type_gaine = "A" Or type_gaine = "a" Then '(1)--gaine acier
      If b = 0 Then '(2) -- recherche d'une section réelle CIRCULAIRE
        D = 1
        v = 1000
        While ns(D, v) <> ns_obj
          D = D + 1
          v = 0
          S = Pi * (D / 1000) ^ 2 / 4
          If S > 0 Then v = Q / 3600 / S
        Wend
        Dc = D
        k = 1.015    '-- coef de tolérance sur les courbes

        If D <= 1000 * k Then Dc = 1000
        If D <= 900 * k Then Dc = 900
        If D <= 800 * k Then Dc = 800
        If D <= 710 * k Then Dc = 710
        If D <= 630 * k Then Dc = 630
        If D <= 560 * k Then Dc = 560
        If D <= 500 * k Then Dc = 500
        If D <= 450 * k Then Dc = 450
        If D <= 400 * k Then Dc = 400
        If D <= 355 * k Then Dc = 355
        If D <= 315 * k Then Dc = 315
        If D <= 250 * k Then Dc = 250
        If D <= 200 * k Then Dc = 200
        If D <= 160 * k Then Dc = 160
        If D <= 125 * k Then Dc = 125
        If D <= 100 * k Then Dc = 100
        If D <= 80 * k Then Dc = 80
        Cells(ligne, 5).Value = Dc  '-- écriture du résultat pour gaine circ
       ' Cells(ligne, 5).Value = D  '-- écriture SANS arrondi
      Else  '(2) -- recherche du coté a de la section RECTANGULAIRE, connaissant b
        a = 1
        v = 1000
        D = (((2 * a * b) / (a + b)) ^ 1.22 * (4 * a * b / Pi) ^ 1.82) ^ (1 / 4.86) 'D équiv
        While ns(D, v) <> ns_obj
          a = a + 1
          D = (((2 * a * b) / (a + b)) ^ 1.22 * (4 * a * b / Pi) ^ 1.82) ^ (1 / 4.86) 'D équiv
          v = 0
          S = Pi * (D / 1000) ^ 2 / 4
          If S > 0 Then v = Q / 3600 / S
        Wend
        a = Int(a / 50 + 0.999) * 50  '-- arrondi au 50 au dessus
        Cells(ligne, 5).Value = a '-- écriture du résultat pour gaine rec
      End If '(2)--
    
    End If '(1)
    
    End Sub
