# Con lo ya compilado, prende de a pocas las reglas rotas a propósito y muestra qué prueba falla. Rama temporal: no se integra.
mkdir -p salida; : > salida/resumen.txt
corre(){ # corre <grupo> <roturas> <proyecto> <prueba…>
  g=$1; m=$2; p=$3; shift 3; f=(); for t in "$@"; do f+=(-method "*.$t*"); done
  MUTANTE="$m" timeout 1200 "tests/ArquitecturaBaseMultitenant.$p/bin/Release/net10.0/ArquitecturaBaseMultitenant.$p" -noColor -noLogo -reporter verbose "${f[@]}" > "salida/$g.log" 2>&1
  c=$?; { echo "== $g [$m] salida $c"; grep -aE "\[FINISHED\]|\[FAIL\]|\[SKIP\]|Total: " "salida/$g.log" | sed -E 's/^ +//; s/ArquitecturaBaseMultitenant\.[A-Za-z.]*Tests\.//' | awk '/\[FAIL\]/{sub(/ \[FAIL\].*/,""); fallo[$0]=1; print "  FALLA " $0; next} /\[FINISHED\]/{n=$0; sub(/ \[FINISHED\].*/,"",n); if(!(n in fallo)) print "  pasa  " n; next} {print "  " $0}' | cut -c1-230; } | tee -a salida/resumen.txt
}
A=Api.IntegrationTests; U=Application.UnitTests
A=Api.IntegrationTests; U=Application.UnitTests
v1=Deleting_an_account_unlinks_its_closed_operations_as_the_domain_does_however_many_there_are
baja=Deleting_an_account_unlinks_its_closed_operations_as_the_domain_does_however_many_there_are
borrar=conversation_with_a_linked_attachment_is_deleted_and_expires
apagado=With_the_module_off_the_sync_does_not_create_the_missing_templates_in_meta
corre 00-sin-romper "" $A $baja Organization_$borrar Platform_$borrar $apagado
corre 01 y1 $A $baja
corre 02 y2 $A $baja
corre 03 y3 $A $baja
corre 04 y4 $A Organization_$borrar
corre 05 y5 $A Organization_$borrar Platform_$borrar
corre 06 y6 $A Organization_$borrar
corre 07 y8 $A Organization_$borrar Platform_$borrar
corre 08 y7 $A $apagado
