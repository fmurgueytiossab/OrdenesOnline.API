/* OrdenesOnline.API - UPDATE integral de la base existente o creada con el Create.
   Unico archivo necesario en SSMS para esquema + carga + Master + grupos + reglas.
   Incluye solicitudes de envio sin duplicados y retirada de NombreResponsableOperacion.
   Seleccione la base indicada. Aplicar=0 SOLO REVISA; Aplicar=1 aplica una transaccion.
   No requiere SQLCMD, Excel instalado, PowerShell, archivos JSON ni scripts auxiliares.
   El lote es una instantanea del Excel conciliado; revalida sus identidades contra OPERSAB.
   Los datos faltantes de las personas excluidas permanecen NULL en preparacion.
   ConservarCarterasFueraExcel mantiene las asignaciones legadas de usuarios fuera del lote.
   AdministradoresIniciales contiene solo a Fernando y Lorena, solicitados explicitamente.
   DniPrimerAdministrador identifica al actor del primer arranque; no depende de IDs anteriores.
   Para una base vacia, ejecutar primero CREATE; restaurar las claves de cifrado antes de altas.
*/
SET NOCOUNT ON;
SET XACT_ABORT ON;
DECLARE @Aplicar bit=0;
DECLARE @ServidorEsperado sysname=N'SvrBD011';
DECLARE @BaseDataweb sysname=N'DATAWEB';
DECLARE @OpersabDatabase sysname=N'OPERSAB';
DECLARE @ActorRepresentanteId int=NULL; -- Se resuelve por el DNI del administrador, sin reutilizar IDs antiguos.
DECLARE @DniPrimerAdministrador varchar(8)=N'72372488';
DECLARE @ConservarCarterasFueraExcel bit=1;
DECLARE @Lote nvarchar(max)=N'{"Fingerprint":"17CC02004511E7DA7D5B2389D6A8585E9E459F5A1B8FDCEA1E5FA0A9F28D8ED8","GeneratedAtUtc":"2026-11-11T15:31:40.9859037+00:00","Personas":[{"Fila":2,"CodigoTrabajador":"0057","DocumentoExcel":"41875110","Dni":"41875110","NombreExcel":"FISCHER PONCE KAY HEINZ","Nombre":"Fischer Ponce Kay Heinz","Correo":"kfischer@seminariosab.com.pe","CorreoOrigen":"kfischer@seminariosab.com.pe","CorreoAnterior":"kfischer@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":false,"SinCartera":false,"Oficina":"Mesa de Negociacion","Grupo":"","Master":false,"EsExterno":false,"AsesorRv":false,"AsesorRf":false,"OperadorRv":true,"OperadorRf":true,"Gestores":["000905","000850"],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0057"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"TITULAR","Opciones":["0057"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0057"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":3,"CodigoTrabajador":"0060","DocumentoExcel":"9337808","Dni":"09337808","NombreExcel":"ROZENBERG ZURIK URI","Nombre":"Rozenberg Zurik Uri","Correo":"urozenberg@seminariosab.com.pe","CorreoOrigen":"urozenberg@seminariosab.com.pe","CorreoAnterior":"urozenberg@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":true,"SinCartera":false,"Oficina":"Mesa de Negociacion","Grupo":"","Master":false,"EsExterno":false,"AsesorRv":false,"AsesorRf":false,"OperadorRv":true,"OperadorRf":true,"Gestores":["000898","000855"],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0060"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"TITULAR","Opciones":["0060"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0060"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":4,"CodigoTrabajador":"0047","DocumentoExcel":"6625383","Dni":"06625383","NombreExcel":"ACHA SILVA JORGE EDUARDO","Nombre":"Acha Silva Jorge Eduardo","Correo":"jacha@seminariosab.com.pe","CorreoOrigen":"jacha@seminariosab.com.pe","CorreoAnterior":"jacha@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":true,"SinCartera":false,"Oficina":"Oficina Onyx","Grupo":"Onyx RV - Leslye","Master":false,"EsExterno":false,"AsesorRv":true,"AsesorRf":false,"OperadorRv":false,"OperadorRf":false,"Gestores":["020287"],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0047"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0083"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":5,"CodigoTrabajador":"0020","DocumentoExcel":"10225943","Dni":"10225943","NombreExcel":"ALCAZAR ESPINOZA VICTOR AUGUSTO","Nombre":"Alcazar Espinoza Victor Augusto","Correo":"valcazar@seminariosab.com.pe","CorreoOrigen":"valcazar@seminariosab.com.pe","CorreoAnterior":"valcazar@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":false,"SinCartera":false,"Oficina":"Oficina Onyx","Grupo":"Onyx RV - Leslye","Master":false,"EsExterno":false,"AsesorRv":true,"AsesorRf":false,"OperadorRv":false,"OperadorRf":false,"Gestores":["007148"],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0020"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0083"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":6,"CodigoTrabajador":"0022","DocumentoExcel":"9121604","Dni":"09121604","NombreExcel":"CALDERON MORALES LUIS ROMULO","Nombre":"Calderon Morales Luis Romulo","Correo":"lcalderon@seminariosab.com.pe","CorreoOrigen":"lcalderon@seminariosab.com.pe","CorreoAnterior":"lcalderon@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":true,"SinCartera":false,"Oficina":"Oficina Onyx","Grupo":"Onyx RV - Canales","Master":false,"EsExterno":false,"AsesorRv":false,"AsesorRf":false,"OperadorRv":true,"OperadorRf":false,"Gestores":["007693"],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0022"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0021"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":7,"CodigoTrabajador":"0021","DocumentoExcel":"9339979","Dni":"09339979","NombreExcel":"CANALES MILLA ANDRES","Nombre":"Canales Milla Andr\u00e9s","Correo":"acanales@seminariosab.com.pe","CorreoOrigen":"acanales@seminariosab.com.pe","CorreoAnterior":"acanales@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":true,"SinCartera":false,"Oficina":"Oficina Onyx","Grupo":"Onyx RV - Canales","Master":false,"EsExterno":false,"AsesorRv":false,"AsesorRf":false,"OperadorRv":true,"OperadorRf":false,"Gestores":["016911"],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0021"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"TITULAR","Opciones":["0021"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":8,"CodigoTrabajador":"0028","DocumentoExcel":"8234668","Dni":"08234668","NombreExcel":"GIHA CONETTA ALBERTO MIGUEL","Nombre":"Giha Conetta Alberto Miguel","Correo":"agiha@seminariosab.com.pe","CorreoOrigen":"agiha@seminariosab.com.pe","CorreoAnterior":"agiha@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":true,"SinCartera":false,"Oficina":"Oficina Onyx","Grupo":"Onyx RV - Leslye","Master":false,"EsExterno":false,"AsesorRv":false,"AsesorRf":false,"OperadorRv":true,"OperadorRf":true,"Gestores":["006246","008149"],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0028"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"TITULAR","Opciones":["0028"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0028"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":9,"CodigoTrabajador":"0031","DocumentoExcel":"8264252","Dni":"08264252","NombreExcel":"HELFER REYNAFARJE CESAR AUGUSTO","Nombre":"Helfer Reynafarje Cesar Augusto","Correo":"chelfer@seminariosab.com.pe","CorreoOrigen":"chelfer@seminariosab.com.pe","CorreoAnterior":"chelfer@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":true,"SinCartera":false,"Oficina":"Oficina Onyx","Grupo":"Onyx RV - Canales","Master":false,"EsExterno":false,"AsesorRv":true,"AsesorRf":false,"OperadorRv":false,"OperadorRf":false,"Gestores":["007623"],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0031"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0021"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":10,"CodigoTrabajador":"0050","DocumentoExcel":"8271891","Dni":"08271891","NombreExcel":"HELFER REYNAFARJE JUAN ALBERTO","Nombre":"Helfer Reynafarje Juan Alberto","Correo":"jhelfer@seminariosab.com.pe","CorreoOrigen":"jhelfer@seminariosab.com.pe","CorreoAnterior":"jhelfer@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":true,"SinCartera":false,"Oficina":"Oficina Onyx","Grupo":"Onyx RV - Canales","Master":false,"EsExterno":false,"AsesorRv":true,"AsesorRf":false,"OperadorRv":false,"OperadorRf":false,"Gestores":["008706"],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0050"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0021"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":11,"CodigoTrabajador":"0045","DocumentoExcel":"9750144","Dni":"09750144","NombreExcel":"HEREDIA CARRANZA LILIANA ISABEL","Nombre":"Heredia Carranza Liliana Isabel","Correo":"lheredia@seminariosab.com.pe","CorreoOrigen":"lheredia@seminariosab.com.pe","CorreoAnterior":"lheredia@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":true,"SinCartera":false,"Oficina":"Oficina Onyx","Grupo":"Onyx RV - Heredia","Master":false,"EsExterno":false,"AsesorRv":false,"AsesorRf":false,"OperadorRv":true,"OperadorRf":false,"Gestores":["007306"],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0045"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"TITULAR","Opciones":["0045"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":12,"CodigoTrabajador":"0033","DocumentoExcel":"9542251","Dni":"09542251","NombreExcel":"KOMETTER BARRIOS ERICK RENATO","Nombre":"Kometter Barrios Erick","Correo":"ekometter@seminariosab.com.pe","CorreoOrigen":"ekometter@seminariosab.com.pe","CorreoAnterior":"ekometter@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":true,"SinCartera":false,"Oficina":"Oficina Onyx","Grupo":"Onyx RV - Heredia","Master":false,"EsExterno":false,"AsesorRv":false,"AsesorRf":false,"OperadorRv":true,"OperadorRf":false,"Gestores":["011076"],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0033"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"TITULAR","Opciones":["0033"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":13,"CodigoTrabajador":"0032","DocumentoExcel":"9390493","Dni":"09390493","NombreExcel":"IRAOLA CACERES ANDRES ANTONIO","Nombre":"Iraola C\u00e1ceres Andr\u00e9s Antonio","Correo":"airaola@seminariosab.com.pe","CorreoOrigen":"airaola@seminariosab.com.pe","CorreoAnterior":"airaola@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":true,"SinCartera":false,"Oficina":"Oficina Onyx","Grupo":"Onyx RV - Leslye","Master":false,"EsExterno":false,"AsesorRv":true,"AsesorRf":false,"OperadorRv":false,"OperadorRf":false,"Gestores":["009741"],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0032"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0083"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":14,"CodigoTrabajador":"0035","DocumentoExcel":"6625344","Dni":"06625344","NombreExcel":"MACHUCA ORTIZ JUAN CARLOS","Nombre":"Machuca Ortiz Juan Carlos","Correo":"jmachuca@seminariosab.com.pe","CorreoOrigen":"jcmachuca@seminariosab.com.pe","CorreoAnterior":"jmachuca@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":true,"SinCartera":false,"Oficina":"Oficina Onyx","Grupo":"Onyx RV - Machuca","Master":false,"EsExterno":false,"AsesorRv":false,"AsesorRf":false,"OperadorRv":true,"OperadorRf":false,"Gestores":["007449"],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0035"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"TITULAR","Opciones":["0035"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":15,"CodigoTrabajador":"0083","DocumentoExcel":"47304382","Dni":"47304382","NombreExcel":"NU\u00d1EZ VEGA LESLY DIANA","Nombre":"Nu\u00f1ez Vega Lesly Diana","Correo":"lnunez@seminariosab.com.pe","CorreoOrigen":"leslynunes@seminariosab.com.pe","CorreoAnterior":"lnunez@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":false,"SinCartera":false,"Oficina":"Oficina Onyx","Grupo":"Onyx RV - Leslye","Master":false,"EsExterno":false,"AsesorRv":false,"AsesorRf":false,"OperadorRv":true,"OperadorRf":false,"Gestores":["002448"],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0083"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"TITULAR","Opciones":["0083"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":16,"CodigoTrabajador":"0040","DocumentoExcel":"7564350","Dni":"07564350","NombreExcel":"SEGOVIA PANDURO JORGE LUIS","Nombre":"Segovia Panduro Jorge Luis","Correo":"jsegovia@seminariosab.com.pe","CorreoOrigen":"jsegovia@seminariosab.com.pe","CorreoAnterior":"jsegovia@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":true,"SinCartera":false,"Oficina":"Oficina Onyx","Grupo":"Onyx RV - Leslye","Master":false,"EsExterno":false,"AsesorRv":true,"AsesorRf":false,"OperadorRv":false,"OperadorRf":false,"Gestores":["002448"],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0040"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"TITULAR","Opciones":["0040"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":17,"CodigoTrabajador":"0023","DocumentoExcel":"7207937","Dni":"07207937","NombreExcel":"CUEVA BALDOVINO LUIS","Nombre":"Cueva Baldovino Luis Bruno","Correo":"lcueva@seminariosab.com.pe","CorreoOrigen":"lcueva@seminariosab.com.pe","CorreoAnterior":"lcueva@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":true,"SinCartera":false,"Oficina":"Oficina Onyx","Grupo":"Onyx RV - Canales","Master":false,"EsExterno":true,"AsesorRv":false,"AsesorRf":false,"OperadorRv":false,"OperadorRf":false,"Gestores":["008949"],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"LISTA","Opciones":["0021"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0021"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":18,"CodigoTrabajador":"0078","DocumentoExcel":"46786405","Dni":"46786405","NombreExcel":"ALCORTA PATI\u00d1O ALONSO","Nombre":"Alcorta Pati\u00f1o Alonso","Correo":"aalcorta@seminariosab.com.pe","CorreoOrigen":"aalcorta@seminariosab.com.pe","CorreoAnterior":"aalcorta@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":false,"SinCartera":false,"Oficina":"Oficina Principal","Grupo":"","Master":false,"EsExterno":false,"AsesorRv":false,"AsesorRf":false,"OperadorRv":false,"OperadorRf":true,"Gestores":["000963"],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"LISTA","Opciones":["0036","0048"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0036","0048"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0078"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":19,"CodigoTrabajador":"0100","DocumentoExcel":"72939811","Dni":"72939811","NombreExcel":"ASPILLAGA SEMINARIO JORGE LUIS","Nombre":"Aspillaga Seminario Jorge Luis","Correo":"jaspillaga@seminariosab.com.pe","CorreoOrigen":"jaspillaga@seminariosab.com.pe","CorreoAnterior":"jaspillaga@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":false,"SinCartera":false,"Oficina":"Oficina Principal","Grupo":"","Master":false,"EsExterno":false,"AsesorRv":false,"AsesorRf":false,"OperadorRv":true,"OperadorRf":true,"Gestores":["025574"],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0100"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0036","0048"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0100"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":20,"CodigoTrabajador":"0121","DocumentoExcel":"46460970","Dni":"46460970","NombreExcel":"BENAVIDES RAEZ ERNESTO MESIAS","Nombre":"Benavidez R\u00e1ez Ernesto","Correo":"ebenavides@seminariosab.com.pe","CorreoOrigen":"ebenavidesr@seminariosab.com.pe","CorreoAnterior":"ebenavides@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":false,"SinCartera":false,"Oficina":"Oficina Principal","Grupo":"","Master":false,"EsExterno":false,"AsesorRv":false,"AsesorRf":false,"OperadorRv":false,"OperadorRf":true,"Gestores":["000905"],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"LISTA","Opciones":["0036","0048"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0036","0048"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0121"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":21,"CodigoTrabajador":"0111","DocumentoExcel":"74769591","Dni":"74769591","NombreExcel":"CRIBILLERO INGA CARLOS ALBERTO","Nombre":"Cribillero Inga Carlos Alberto","Correo":"ccribillero@seminariosab.com.pe","CorreoOrigen":"ccribillero@seminariosab.com.pe","CorreoAnterior":"ccribillero@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":false,"SinCartera":false,"Oficina":"Oficina Principal","Grupo":"","Master":false,"EsExterno":false,"AsesorRv":false,"AsesorRf":false,"OperadorRv":true,"OperadorRf":true,"Gestores":["001167"],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0111"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0036","0048"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0111"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":22,"CodigoTrabajador":"0106","DocumentoExcel":"10263189","Dni":"10263189","NombreExcel":"ELCOROBARRUTIA ESTREMADOYRO HUGO","Nombre":"Elcorobarrutia Estremadoyro Hugo","Correo":"helcorobarrutia@seminariosab.com.pe","CorreoOrigen":"helcorobarrutia@seminariosab.com.pe","CorreoAnterior":"helcorobarrutia@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":false,"SinCartera":false,"Oficina":"Oficina Principal","Grupo":"","Master":false,"EsExterno":false,"AsesorRv":true,"AsesorRf":true,"OperadorRv":false,"OperadorRf":false,"Gestores":["001159"],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0106"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0036","0048"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0106"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":23,"CodigoTrabajador":"0029","DocumentoExcel":"9393190","Dni":"09393190","NombreExcel":"GALLO LOMBARDO GUSTAVO RAUL","Nombre":"Gallo Lombardo Gustavo","Correo":"ggallo@seminariosab.com.pe","CorreoOrigen":"ggallo@seminariosab.com.pe","CorreoAnterior":"ggallo@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":true,"SinCartera":false,"Oficina":"Oficina Principal","Grupo":"","Master":false,"EsExterno":false,"AsesorRv":true,"AsesorRf":true,"OperadorRv":false,"OperadorRf":false,"Gestores":["001800"],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0029"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0036","0048"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0029"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":24,"CodigoTrabajador":"0070","DocumentoExcel":"40515067","Dni":"40515067","NombreExcel":"GODOY BLANCO JOSE CARLOS","Nombre":"Godoy Blanco Jose Carlos","Correo":"jgodoy@seminariosab.com.pe","CorreoOrigen":"jgodoy@seminariosab.com.pe","CorreoAnterior":"jgodoy@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":false,"SinCartera":false,"Oficina":"Oficina Principal","Grupo":"","Master":false,"EsExterno":false,"AsesorRv":false,"AsesorRf":false,"OperadorRv":true,"OperadorRf":true,"Gestores":["000916","000915"],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0070"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"TITULAR","Opciones":["0070"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0070"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":25,"CodigoTrabajador":"0061","DocumentoExcel":"9673045","Dni":"09673045","NombreExcel":"LECI\u00d1ANA FALCONI EDUARDO JULIO","Nombre":"Leci\u00f1ana Falconi Eduardo Julio","Correo":"eleci\u00f1ana@seminariosab.com.pe","CorreoOrigen":"elecinana@mccseminario.com","CorreoAnterior":"eleci\u00f1ana@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":true,"SinCartera":false,"Oficina":"Oficina Principal","Grupo":"","Master":false,"EsExterno":false,"AsesorRv":true,"AsesorRf":false,"OperadorRv":false,"OperadorRf":false,"Gestores":["017823","000740"],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0061"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0036","0048"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":26,"CodigoTrabajador":"0119","DocumentoExcel":"75534785","Dni":"75534785","NombreExcel":"LOPEZ FERNANDEZ JHOANA","Nombre":"L\u00f3pez Fern\u00e1ndez Jhoana","Correo":"jlopez@seminariosab.com.pe","CorreoOrigen":"jlopez@seminariosab.com.pe","CorreoAnterior":"jlopez@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":false,"SinCartera":true,"Oficina":"Oficina Principal","Grupo":"","Master":false,"EsExterno":false,"AsesorRv":false,"AsesorRf":false,"OperadorRv":true,"OperadorRf":true,"Gestores":[],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0119"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0036","0048"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0119"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":27,"CodigoTrabajador":"0110","DocumentoExcel":"10809684","Dni":"10809684","NombreExcel":"MALCA ARCE HECTOR DANIEL","Nombre":"Malca Arce Hector Daniel","Correo":"hmalca@seminariosab.com.pe","CorreoOrigen":"dmalca@seminariosab.com.pe","CorreoAnterior":"hmalca@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":false,"SinCartera":false,"Oficina":"Oficina Principal","Grupo":"","Master":false,"EsExterno":false,"AsesorRv":false,"AsesorRf":false,"OperadorRv":true,"OperadorRf":true,"Gestores":["001165"],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0110"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"TITULAR","Opciones":["0110"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0110"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":28,"CodigoTrabajador":"0113","DocumentoExcel":"20111602","Dni":"20111602","NombreExcel":"MIRANDA ALZAMORA WALTER ALBERTO","Nombre":"Miranda Alzamora Walter Alberto","Correo":"wmiranda@seminariosab.com.pe","CorreoOrigen":"wmiranda@seminariosab.com.pe","CorreoAnterior":"wmiranda@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":false,"SinCartera":false,"Oficina":"Oficina Principal","Grupo":"","Master":false,"EsExterno":false,"AsesorRv":false,"AsesorRf":false,"OperadorRv":true,"OperadorRf":true,"Gestores":["001202"],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0113"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"TITULAR","Opciones":["0113"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0113"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":29,"CodigoTrabajador":"0036","DocumentoExcel":"10359205","Dni":"10359205","NombreExcel":"MOSQUEIRA ROJAS SONIA","Nombre":"Mosqueira Rojas Sonia","Correo":"smosqueira@seminariosab.com.pe","CorreoOrigen":"smosqueira@seminariosab.com.pe","CorreoAnterior":"smosqueira@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":false,"SinCartera":false,"Oficina":"Oficina Principal","Grupo":"","Master":true,"EsExterno":false,"AsesorRv":false,"AsesorRf":false,"OperadorRv":true,"OperadorRf":true,"Gestores":["000526"],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0036"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"TITULAR","Opciones":["0036"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0036"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":30,"CodigoTrabajador":"0116","DocumentoExcel":"77154271","Dni":"77154271","NombreExcel":"OTAEGUI ORTEGA JOSE LUIS","Nombre":"Otaegui Jos\u00e9 Luis","Correo":"jlotaegui@seminariosab.com.pe","CorreoOrigen":"jlotaegui@seminariosab.com.pe","CorreoAnterior":"jlotaegui@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":false,"SinCartera":false,"Oficina":"Oficina Principal","Grupo":"","Master":false,"EsExterno":false,"AsesorRv":false,"AsesorRf":false,"OperadorRv":false,"OperadorRf":true,"Gestores":["001346"],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"LISTA","Opciones":["0036","0048"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0036","0048"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0116"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":31,"CodigoTrabajador":"0094","DocumentoExcel":"46804869","Dni":"46804869","NombreExcel":"PACHECO FERNANDEZ FERNANDO RENATO","Nombre":"Pacheco Fernandez Fernando Renato","Correo":"fpacheco@seminariosab.com.pe","CorreoOrigen":"rpacheco@seminariosab.com.pe","CorreoAnterior":"fpacheco@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":false,"SinCartera":false,"Oficina":"Oficina Principal","Grupo":"","Master":false,"EsExterno":false,"AsesorRv":false,"AsesorRf":false,"OperadorRv":false,"OperadorRf":true,"Gestores":["000574"],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"LISTA","Opciones":["0036","0048"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0036","0048"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0094"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":32,"CodigoTrabajador":"0073","DocumentoExcel":"43665933","Dni":"43665933","NombreExcel":"PASTOR CAZORLA FERNANDO ALEJANDRO","Nombre":"Pastor Cazorla Fernando Alejandro","Correo":"fpastor@seminariosab.com.pe","CorreoOrigen":"fpastor@seminariosab.com.pe","CorreoAnterior":"fpastor@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":false,"SinCartera":false,"Oficina":"Oficina Principal","Grupo":"","Master":false,"EsExterno":false,"AsesorRv":false,"AsesorRf":false,"OperadorRv":false,"OperadorRf":true,"Gestores":["000973"],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"LISTA","Opciones":["0036","0048"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0036","0048"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0073"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":33,"CodigoTrabajador":"0009","DocumentoExcel":"8400794","Dni":"08400794","NombreExcel":"PE\u00d1A GONZALES BLANCA GRACIELA","Nombre":"Pe\u00f1a Gonzales Blanca Graciela","Correo":"bpe\u00f1a@seminariosab.com.pe","CorreoOrigen":"gpena@seminariosab.com.pe","CorreoAnterior":"bpe\u00f1a@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":true,"SinCartera":true,"Oficina":"Oficina Principal","Grupo":"","Master":false,"EsExterno":false,"AsesorRv":false,"AsesorRf":false,"OperadorRv":true,"OperadorRf":false,"Gestores":[],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0009"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0036","0048"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":34,"CodigoTrabajador":"0117","DocumentoExcel":"10003942","Dni":"10003942","NombreExcel":"RAMOS MAITA GUSTAVO ADOLFO","Nombre":"Ramos Maita Gustavo Adolfo","Correo":"gramos@seminariosab.com.pe","CorreoOrigen":"gramos@seminariosab.com.pe","CorreoAnterior":"gramos@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":false,"SinCartera":false,"Oficina":"Oficina Principal","Grupo":"","Master":false,"EsExterno":false,"AsesorRv":true,"AsesorRf":true,"OperadorRv":false,"OperadorRf":false,"Gestores":["027851"],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0117"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0036","0048"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0117"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":35,"CodigoTrabajador":"0101","DocumentoExcel":"41165331","Dni":"41165331","NombreExcel":"REYMER ULLOA DANNY","Nombre":"Reymer Ulloa Danny","Correo":"dreymer@seminariosab.com.pe","CorreoOrigen":"dreymer@seminariosab.com.pe","CorreoAnterior":"dreymer@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":false,"SinCartera":false,"Oficina":"Oficina Principal","Grupo":"","Master":false,"EsExterno":false,"AsesorRv":true,"AsesorRf":false,"OperadorRv":false,"OperadorRf":true,"Gestores":["001131"],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0101"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0036","0048"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0101"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":36,"CodigoTrabajador":"0086","DocumentoExcel":"40560224","Dni":"40560224","NombreExcel":"TAPIA LIENDO SERGIO ALBERTO","Nombre":"Tapia Liendo Sergio Alberto","Correo":"stapia@seminariosab.com.pe","CorreoOrigen":"stapia@seminariosab.com.pe","CorreoAnterior":"stapia@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":false,"SinCartera":false,"Oficina":"Oficina Principal","Grupo":"","Master":false,"EsExterno":false,"AsesorRv":false,"AsesorRf":false,"OperadorRv":true,"OperadorRf":true,"Gestores":["000959","000932"],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0086"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0036","0048"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0086"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":37,"CodigoTrabajador":"0104","DocumentoExcel":"70150853","Dni":"70150853","NombreExcel":"TORRES CALDERON DE VETTORI JUAN DIEGO","Nombre":"Torres Calderon De Vettori Juan Diego","Correo":"jtorres@seminariosab.com.pe","CorreoOrigen":"jtorres@seminariosab.com.pe","CorreoAnterior":"jtorres@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":false,"SinCartera":false,"Oficina":"Oficina Principal","Grupo":"","Master":false,"EsExterno":false,"AsesorRv":true,"AsesorRf":false,"OperadorRv":false,"OperadorRf":false,"Gestores":["026695"],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0104"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0036","0048"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":38,"CodigoTrabajador":"0048","DocumentoExcel":"41961674","Dni":"41961674","NombreExcel":"VILLAFUERTE TORREJON CECILIA","Nombre":"Villafuerte Torrejon Cecilia","Correo":"cvillafuerte@seminariosab.com.pe","CorreoOrigen":"cvillafuerte@seminariosab.com.pe","CorreoAnterior":"cvillafuerte@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":false,"SinCartera":true,"Oficina":"Oficina Principal","Grupo":"","Master":true,"EsExterno":false,"AsesorRv":false,"AsesorRf":false,"OperadorRv":true,"OperadorRf":true,"Gestores":[],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0048"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"TITULAR","Opciones":["0048"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0048"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":39,"CodigoTrabajador":"0120","DocumentoExcel":"73233764","Dni":"73233764","NombreExcel":"ZAPATA CARPIO ANGELA DANIELA","Nombre":"Zapata Carpio Angela","Correo":"azapata@seminariosab.com.pe","CorreoOrigen":"angelazapatacarpio@gmail.com","CorreoAnterior":"azapata@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":false,"SinCartera":true,"Oficina":"Oficina Principal","Grupo":"","Master":false,"EsExterno":false,"AsesorRv":false,"AsesorRf":false,"OperadorRv":true,"OperadorRf":true,"Gestores":[],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0120"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0036","0048"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0120"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":40,"CodigoTrabajador":"0079","DocumentoExcel":"8219029","Dni":"08219029","NombreExcel":"BARROS NESTOR","Nombre":"Barros Escudero Nestor Carlos","Correo":"nbarros@seminariosab.com.pe","CorreoOrigen":"nbarros@seminariosab.com.pe","CorreoAnterior":"nbarros@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":true,"SinCartera":false,"Oficina":"Oficina Principal","Grupo":"","Master":false,"EsExterno":true,"AsesorRv":false,"AsesorRf":false,"OperadorRv":false,"OperadorRf":false,"Gestores":["000592","000772"],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"LISTA","Opciones":["0036","0048"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0036","0048"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0079"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":41,"CodigoTrabajador":"","DocumentoExcel":"","Dni":"","NombreExcel":"PASTOR RAFAEL","Nombre":"PASTOR RAFAEL","Correo":null,"CorreoOrigen":"","CorreoAnterior":"rpastor@seminariosab.com.pe","CorregirCorreo":false,"Excluida":true,"Motivo":"Stand by solicitado. Cliente 001725 y DNI 07276763 verificados en OPERSAB; correo rpastor@seminariosab.com.pe confirmado. No cargar esta persona.","PendingData":{"CodigoTrabajador":null,"Dni":null,"CorreoCorporativo":"rpastor@seminariosab.com.pe"},"ConfirmarCero":false,"SinCartera":true,"Oficina":"Oficina Principal","Grupo":"","Master":false,"EsExterno":true,"AsesorRv":false,"AsesorRf":false,"OperadorRv":false,"OperadorRf":false,"Gestores":[],"Reglas":[]},{"Fila":42,"CodigoTrabajador":"0118","DocumentoExcel":"48808636","Dni":"48808636","NombreExcel":"NAKASHIMA ALVA SERGIO ANDRES","Nombre":"Nakashima Alva Sergio Andres","Correo":"snakashima@seminariosab.com.pe","CorreoOrigen":"snakashima@seminariosab.com.pe","CorreoAnterior":"snakashima@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":false,"SinCartera":false,"Oficina":"Oficina Principal","Grupo":"","Master":false,"EsExterno":true,"AsesorRv":false,"AsesorRf":false,"OperadorRv":false,"OperadorRf":false,"Gestores":["001285","001286","001287"],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"LISTA","Opciones":["0036","0048"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0036","0048"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"TITULAR","Opciones":["0118"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]},{"Fila":43,"CodigoTrabajador":"0034","DocumentoExcel":"7633989","Dni":"07633989","NombreExcel":"MOROTE CARRE\u00d1O LUIS ENRIQUE","Nombre":"Morote Carre\u00f1o Luis Enrique","Correo":"lmorote@seminariosab.com.pe","CorreoOrigen":"lmorote@seminariosab.com.pe","CorreoAnterior":"lmorote@seminariosab.com.pe","CorregirCorreo":false,"Excluida":false,"Motivo":null,"PendingData":null,"ConfirmarCero":true,"SinCartera":false,"Oficina":"Oficina Onyx","Grupo":"Onyx RV - Canales","Master":false,"EsExterno":true,"AsesorRv":false,"AsesorRf":false,"OperadorRv":false,"OperadorRf":false,"Gestores":["009746"],"Reglas":[{"Renta":"RV","Accion":"ENVIO_ORDEN","Modo":"LISTA","Opciones":["0021"],"Diferida":false},{"Renta":"RV","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0021"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_ORDEN","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false},{"Renta":"RF","Accion":"ENVIO_OPERACION","Modo":"LISTA","Opciones":["0078","0100","0116","0119"],"Diferida":false}]}],"Grupos":[{"Orden":0,"Nombre":"Master","Padre":null,"Global":true},{"Orden":1,"Nombre":"Mesa de Negociacion","Padre":"Master","Global":false},{"Orden":2,"Nombre":"Oficina Onyx","Padre":"Master","Global":false},{"Orden":3,"Nombre":"Oficina Principal","Padre":"Master","Global":false},{"Orden":4,"Nombre":"Onyx RV - Canales","Padre":"Oficina Onyx","Global":false},{"Orden":5,"Nombre":"Onyx RV - Heredia","Padre":"Oficina Onyx","Global":false},{"Orden":6,"Nombre":"Onyx RV - Leslye","Padre":"Oficina Onyx","Global":false},{"Orden":7,"Nombre":"Onyx RV - Machuca","Padre":"Oficina Onyx","Global":false}],"AdministradoresIniciales":[{"Nombre":"Fernando Murgueytio","Dni":"72372488","Correo":"fmurgueytio@seminariosab.com.pe"},{"Nombre":"Lorena Romero","Dni":"72565181","Correo":"lromero@seminariosab.com.pe"}]}';
DECLARE @HuellaLote varbinary(32)=0x076F2113D208BA2A5D2F6406865C408672A96EACDD6EA9CE7BDAEFD6898AAFB5;
IF @ServidorEsperado IS NULL OR @BaseDataweb IS NULL OR @OpersabDatabase IS NULL
 OR DB_NAME()<>@BaseDataweb OR CONVERT(sysname,SERVERPROPERTY('ServerName'))<>@ServidorEsperado
 THROW 51200,'Servidor/base distintos del destino revisado. No se modifica ninguna fila.',1;
IF DB_ID(@OpersabDatabase) IS NULL OR ISJSON(@Lote)<>1 THROW 51201,'Origen o lote invalido.',1;
IF HASHBYTES('SHA2_256',CONVERT(varbinary(max),@Lote))<>@HuellaLote THROW 51225,'El lote fue modificado despues de generarlo. No edite el JSON integrado; regenere el Update.',1;
IF OBJECT_ID('dbo.UserRepresentante','U') IS NULL OR OBJECT_ID('dbo.CodeRepresentante','U') IS NULL OR OBJECT_ID('dbo.Propuesta','U') IS NULL
 THROW 51202,'Faltan las tablas originales del API. Para una base vacia ejecute CREATE primero.',1;
IF @@TRANCOUNT<>0 THROW 51203,'Ejecute este archivo sin una transaccion externa abierta.',1;
BEGIN TRY
 BEGIN TRANSACTION;
 DECLARE @lock int,@mode varchar(9)=CASE WHEN @Aplicar=1 THEN 'Exclusive' ELSE 'Shared' END;
 EXEC @lock=sys.sp_getapplock @Resource=N'OrdenesOnline.Representantes',@LockMode=@mode,@LockOwner=N'Transaction',@LockTimeout=10000;
 IF @lock<0 THROW 51204,'Configuracion ocupada.',1;
-- BEGIN ESQUEMA CONSOLIDADO
IF @Aplicar=1
BEGIN
 EXEC(N'-- Objetos base requeridos por el API. Sin cambios a claves ni contrasenas existentes.

IF COL_LENGTH(''dbo.Propuesta'',''estado'') IS NULL ALTER TABLE dbo.Propuesta ADD estado varchar(20) NULL;

IF OBJECT_ID(N''dbo.Token'',N''U'') IS NULL
BEGIN
    CREATE TABLE [dbo].[Token]
    (
        [TokenId] [int] IDENTITY(1,1) NOT NULL,
        [UserId] [int] NOT NULL,
        [PropuestaId] [int] NULL,
        [TokenHash] [char](64) NOT NULL,
        [Type] [varchar](20) NOT NULL,
        [CreatedAt] [datetime2](3) NOT NULL,
        [ExpiresAt] [datetime2](3) NOT NULL,
        [IsUsed] [bit] NOT NULL CONSTRAINT [DF_Token_IsUsed] DEFAULT (0),
        [IsRevoked] [bit] NOT NULL CONSTRAINT [DF_Token_IsRevoked] DEFAULT (0),
        CONSTRAINT [PK_Token] PRIMARY KEY CLUSTERED ([TokenId]),
        CONSTRAINT [FK_Token_UserRepresentante] FOREIGN KEY ([UserId]) REFERENCES [dbo].[UserRepresentante] ([RepresentanteId]),
        CONSTRAINT [FK_Token_Propuesta] FOREIGN KEY ([PropuestaId]) REFERENCES [dbo].[Propuesta] ([PropuestaId]),
        CONSTRAINT [CK_Token_Type] CHECK ([Type] IN (''proposal_review'',''password_reset''))
    );
END;

IF OBJECT_ID(N''dbo.PropuestaDocuSign'',N''U'') IS NULL
BEGIN
    CREATE TABLE dbo.PropuestaDocuSign
    (
        PropuestaDocuSignId bigint IDENTITY(1,1) NOT NULL,
        PropuestaId int NOT NULL,
        EnvelopeId uniqueidentifier NOT NULL,
        AccountId uniqueidentifier NOT NULL,
        TemplateId uniqueidentifier NOT NULL,
        EstadoSobre varchar(30) NOT NULL,
        FirmasRequeridas tinyint NOT NULL,
        EsVigente bit NOT NULL
            CONSTRAINT DF_PropuestaDocuSign_EsVigente DEFAULT (1),
        FechaRegistroUtc datetime2(3) NOT NULL
            CONSTRAINT DF_PropuestaDocuSign_FechaRegistroUtc DEFAULT (SYSUTCDATETIME()),
        FechaEnvioUtc datetime2(3) NULL,
        FechaCompletadoUtc datetime2(3) NULL,
        FechaCambioEstadoUtc datetime2(3) NULL,
        VersionFila rowversion NOT NULL,

        CONSTRAINT PK_PropuestaDocuSign
            PRIMARY KEY (PropuestaDocuSignId),
        CONSTRAINT FK_PropuestaDocuSign_Propuesta
            FOREIGN KEY (PropuestaId) REFERENCES dbo.propuesta (PropuestaId),
        CONSTRAINT CK_PropuestaDocuSign_FirmasRequeridas
            CHECK (FirmasRequeridas IN (1, 2, 3))
    );
END;

IF OBJECT_ID(N''dbo.PropuestaDocuSignFirmante'',N''U'') IS NULL
BEGIN
    CREATE TABLE dbo.PropuestaDocuSignFirmante
    (
        PropuestaDocuSignFirmanteId bigint IDENTITY(1,1) NOT NULL,
        PropuestaDocuSignId bigint NOT NULL,
        RecipientId varchar(64) NOT NULL,
        Funcion varchar(30) NOT NULL,
        Nombre nvarchar(200) NOT NULL,
        Celular varchar(20) NOT NULL,
        EstadoFirmante varchar(30) NOT NULL,
        FechaFirmaUtc datetime2(3) NULL,
        FechaRegistroUtc datetime2(3) NOT NULL
            CONSTRAINT DF_PropuestaDocuSignFirmante_FechaRegistroUtc DEFAULT (SYSUTCDATETIME()),
        VersionFila rowversion NOT NULL,

        CONSTRAINT PK_PropuestaDocuSignFirmante
            PRIMARY KEY (PropuestaDocuSignFirmanteId),
        CONSTRAINT FK_PropuestaDocuSignFirmante_Sobre
            FOREIGN KEY (PropuestaDocuSignId)
            REFERENCES dbo.PropuestaDocuSign (PropuestaDocuSignId),
        CONSTRAINT UQ_PropuestaDocuSignFirmante_Recipient
            UNIQUE (PropuestaDocuSignId, RecipientId),
        CONSTRAINT UQ_PropuestaDocuSignFirmante_Funcion
            UNIQUE (PropuestaDocuSignId, Funcion),
        CONSTRAINT CK_PropuestaDocuSignFirmante_Funcion
            CHECK (Funcion IN (''Cliente'', ''Titular1'', ''Titular2'', ''Titular3'')),
        CONSTRAINT CK_PropuestaDocuSignFirmante_Recipient
            CHECK (LEN(LTRIM(RTRIM(RecipientId))) > 0),
        CONSTRAINT CK_PropuestaDocuSignFirmante_Nombre
            CHECK (LEN(LTRIM(RTRIM(Nombre))) > 0),
        CONSTRAINT CK_PropuestaDocuSignFirmante_Celular
            CHECK (LEN(LTRIM(RTRIM(Celular))) > 0)
    );
END;

-- Compatibilidad de instalaciones previas de DocuSign: conserva la fecha y amplia a tres titulares.
IF COL_LENGTH(''dbo.PropuestaDocuSign'',''FechaEstadoUtc'') IS NOT NULL
BEGIN
 IF COL_LENGTH(''dbo.PropuestaDocuSign'',''FechaCambioEstadoUtc'') IS NOT NULL
  THROW 51226,''Existen ambas columnas de fecha DocuSign; conciliar antes de actualizar.'',1;
 EXEC sys.sp_rename N''dbo.PropuestaDocuSign.FechaEstadoUtc'',N''FechaCambioEstadoUtc'',N''COLUMN'';
END;
IF COL_LENGTH(''dbo.PropuestaDocuSign'',''FechaCambioEstadoUtc'') IS NULL OR COL_LENGTH(''dbo.PropuestaDocuSignFirmante'',''RecipientId'') IS NULL
 THROW 51226,''Esquema DocuSign previo incompatible; no se inventan fechas ni destinatarios.'',1;
IF EXISTS(SELECT 1 FROM sys.check_constraints WHERE parent_object_id=OBJECT_ID(''dbo.PropuestaDocuSign'') AND name=''CK_PropuestaDocuSign_FirmasRequeridas'' AND definition NOT LIKE ''%3%'')
BEGIN
 ALTER TABLE dbo.PropuestaDocuSign DROP CONSTRAINT CK_PropuestaDocuSign_FirmasRequeridas;
 ALTER TABLE dbo.PropuestaDocuSign WITH CHECK ADD CONSTRAINT CK_PropuestaDocuSign_FirmasRequeridas CHECK(FirmasRequeridas IN(1,2,3));
END;
IF EXISTS(SELECT 1 FROM sys.check_constraints WHERE parent_object_id=OBJECT_ID(''dbo.PropuestaDocuSignFirmante'') AND name=''CK_PropuestaDocuSignFirmante_Funcion'' AND definition NOT LIKE ''%Titular3%'')
BEGIN
 ALTER TABLE dbo.PropuestaDocuSignFirmante DROP CONSTRAINT CK_PropuestaDocuSignFirmante_Funcion;
 ALTER TABLE dbo.PropuestaDocuSignFirmante WITH CHECK ADD CONSTRAINT CK_PropuestaDocuSignFirmante_Funcion CHECK(Funcion IN(''Cliente'',''Titular1'',''Titular2'',''Titular3''));
END;

IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(''dbo.Token'') AND name=''IX_Token_TokenHash'')
    CREATE UNIQUE INDEX [IX_Token_TokenHash] ON [dbo].[Token] ([TokenHash]);

IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(''dbo.Token'') AND name=''IX_Token_UserId_Type'')
    CREATE INDEX [IX_Token_UserId_Type] ON [dbo].[Token] ([UserId],[Type]);

IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(''dbo.PropuestaDocuSign'') AND name=''UX_PropuestaDocuSign_Sobre'')
    CREATE UNIQUE INDEX UX_PropuestaDocuSign_Sobre
        ON dbo.PropuestaDocuSign (AccountId, EnvelopeId);

IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(''dbo.PropuestaDocuSign'') AND name=''UX_PropuestaDocuSign_PropuestaVigente'')
    CREATE UNIQUE INDEX UX_PropuestaDocuSign_PropuestaVigente
        ON dbo.PropuestaDocuSign (PropuestaId)
        WHERE EsVigente = 1;

IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(''dbo.PropuestaDocuSign'') AND name=''IX_PropuestaDocuSign_Historial'')
    CREATE INDEX IX_PropuestaDocuSign_Historial
        ON dbo.PropuestaDocuSign (PropuestaId, FechaRegistroUtc DESC);

IF OBJECT_ID(N''dbo.usp_EncryptText'',N''P'') IS NULL
    EXEC(N''CREATE PROCEDURE [dbo].[usp_EncryptText]
    @TextToEncrypt NVARCHAR(MAX), @EncryptedText VARBINARY(MAX) OUTPUT
AS
BEGIN
    OPEN SYMMETRIC KEY DATAWEB_KEY DECRYPTION BY CERTIFICATE DATAWEB_CERTIFICATE;
    SET @EncryptedText = ENCRYPTBYKEY(KEY_GUID(''''DATAWEB_KEY''''), @TextToEncrypt);
    CLOSE SYMMETRIC KEY DATAWEB_KEY;
END;'');

IF OBJECT_ID(N''dbo.usp_DecryptText'',N''P'') IS NULL
    EXEC(N''CREATE PROCEDURE [dbo].[usp_DecryptText]
    @EncryptedText VARBINARY(MAX), @decryptedText NVARCHAR(MAX) OUTPUT
AS
BEGIN
    OPEN SYMMETRIC KEY DATAWEB_KEY DECRYPTION BY CERTIFICATE DATAWEB_CERTIFICATE;
    SET @decryptedText = CONVERT(NVARCHAR(MAX), DECRYPTBYKEY(@EncryptedText));
    CLOSE SYMMETRIC KEY DATAWEB_KEY;
END;'');

IF OBJECT_ID(N''dbo.usp_getRepresentantePassword'',N''P'') IS NULL
    EXEC(N''CREATE PROCEDURE [dbo].[usp_getRepresentantePassword] @correo VARCHAR(50)
AS
BEGIN
    DECLARE @encryptedPassword VARBINARY(MAX), @decryptedPassword NVARCHAR(MAX);
    SELECT @encryptedPassword = [Password] FROM dbo.UserRepresentante WHERE Correo_Corporativo=@correo;
    EXECUTE dbo.usp_DecryptText @encryptedPassword, @decryptedPassword OUTPUT;
    SELECT @decryptedPassword;
END;'');

IF OBJECT_ID(N''dbo.usp_isValidRepresentantePassword'',N''P'') IS NULL
    EXEC(N''CREATE PROCEDURE [dbo].[usp_isValidRepresentantePassword] @correo VARCHAR(50), @password VARCHAR(100)
AS
BEGIN
    DECLARE @encryptedPassword VARBINARY(MAX), @decryptedPassword NVARCHAR(20);
    SELECT @encryptedPassword = [Password] FROM dbo.UserRepresentante WHERE Correo_Corporativo=@correo;
    EXECUTE dbo.usp_DecryptText @encryptedPassword, @decryptedPassword OUTPUT;
    SELECT IsValid = CASE WHEN @decryptedPassword=@password THEN 1 ELSE 0 END, RepresentanteId
    FROM dbo.UserRepresentante WHERE Correo_Corporativo=@correo;
END;'');

IF OBJECT_ID(N''dbo.usp_updateRepresentantePassword'',N''P'') IS NULL
    EXEC(N''CREATE PROCEDURE [dbo].[usp_updateRepresentantePassword] @correo VARCHAR(50), @password NVARCHAR(MAX)
AS
BEGIN
    DECLARE @encryptedPassword VARBINARY(MAX), @sql NVARCHAR(MAX);
    EXECUTE dbo.usp_EncryptText @password, @encryptedPassword OUTPUT;
    UPDATE dbo.UserRepresentante SET [Password]=@encryptedPassword WHERE Correo_Corporativo=@correo;
    RETURN @@ROWCOUNT;
END;'');
');
 EXEC(N'/* Actualizacion incremental DATAWEB. No carga personas ni gestores ni concede administradores.
   Ejecutar solo tras respaldo/revision. Repetible; conserva CodeRepresentante y datos historicos.
   La activacion funcional requiere cargar/validar asignaciones y reglas (ver README).
*/
SET XACT_ABORT ON;
IF OBJECT_ID(N''dbo.UserRepresentante'',N''U'') IS NULL OR OBJECT_ID(N''dbo.CodeRepresentante'',N''U'') IS NULL
 OR OBJECT_ID(N''dbo.Propuesta'',N''U'') IS NULL
 THROW 51100, ''Faltan las tablas base de DATAWEB; no ejecutar UPDATE en una base vacia.'', 1;
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID(N''dbo.CodeRepresentante'') AND name=''Cosabcli'' AND (TYPE_NAME(user_type_id)<>''char'' OR max_length<>6))
 THROW 51101, ''CodeRepresentante.Cosabcli no coincide con el esquema verificado char(6).'', 1;
BEGIN TRY
 BEGIN TRANSACTION;
 -- Compatibilidad con instalaciones que ya aplicaron el nombre anterior.
 IF COL_LENGTH(''dbo.UserRepresentante'',''CodigoPersonalOpersab'') IS NOT NULL
 BEGIN
  IF COL_LENGTH(''dbo.UserRepresentante'',''CodigoTrabajador'') IS NOT NULL
   THROW 51140,''Existen ambos nombres del codigo de trabajador; conciliar antes de actualizar.'',1;
  IF EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(''dbo.UserRepresentante'') AND name=''UX_UserRepresentante_CodigoPersonal'')
   DROP INDEX UX_UserRepresentante_CodigoPersonal ON dbo.UserRepresentante;
  EXEC sys.sp_rename N''dbo.UserRepresentante.CodigoPersonalOpersab'',N''CodigoTrabajador'',N''COLUMN'';
 END;
 IF COL_LENGTH(''dbo.UserRepresentante'',''CodigoTrabajador'') IS NULL
  ALTER TABLE dbo.UserRepresentante ADD CodigoTrabajador varchar(4) NULL;
 IF COL_LENGTH(''dbo.UserRepresentante'',''Activo'') IS NULL
  ALTER TABLE dbo.UserRepresentante ADD Activo bit NOT NULL CONSTRAINT DF_UserRepresentante_Activo DEFAULT(1) WITH VALUES;
 IF COL_LENGTH(''dbo.UserRepresentante'',''EsAdministradorRepresentantes'') IS NOT NULL
 BEGIN
  IF COL_LENGTH(''dbo.UserRepresentante'',''EsAdmin'') IS NOT NULL
   THROW 51141,''Existen EsAdmin y EsAdministradorRepresentantes; conciliar antes de actualizar.'',1;
  EXEC sys.sp_rename N''dbo.UserRepresentante.EsAdministradorRepresentantes'',N''EsAdmin'',N''COLUMN'';
 END;
 IF COL_LENGTH(''dbo.UserRepresentante'',''EsAdmin'') IS NULL
  ALTER TABLE dbo.UserRepresentante ADD EsAdmin bit NOT NULL CONSTRAINT DF_UserRepresentante_Admin DEFAULT(0) WITH VALUES;
 IF COL_LENGTH(''dbo.UserRepresentante'',''EsExterno'') IS NULL
  ALTER TABLE dbo.UserRepresentante ADD EsExterno bit NOT NULL CONSTRAINT DF_UserRepresentante_Externo DEFAULT(0) WITH VALUES;
 IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(''dbo.UserRepresentante'') AND name=''UX_UserRepresentante_CodigoTrabajador'')
  EXEC(N''CREATE UNIQUE INDEX UX_UserRepresentante_CodigoTrabajador ON dbo.UserRepresentante(CodigoTrabajador) WHERE CodigoTrabajador IS NOT NULL;'');
 -- Los duplicados requieren correccion explicita; nunca se borran ni se fusionan usuarios.
 IF EXISTS(SELECT Dni FROM dbo.UserRepresentante GROUP BY Dni HAVING COUNT(*)>1)
  OR EXISTS(SELECT LOWER(LTRIM(RTRIM(Correo_Corporativo))) FROM dbo.UserRepresentante GROUP BY LOWER(LTRIM(RTRIM(Correo_Corporativo))) HAVING COUNT(*)>1)
  THROW 51104,''Hay DNI o correos duplicados. Conciliar antes de aplicar la actualizacion.'',1;
 IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(''dbo.UserRepresentante'') AND name=''UX_UserRepresentante_Dni'')
  CREATE UNIQUE INDEX UX_UserRepresentante_Dni ON dbo.UserRepresentante(Dni);
 IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(''dbo.UserRepresentante'') AND name=''UX_UserRepresentante_Correo'')
  CREATE UNIQUE INDEX UX_UserRepresentante_Correo ON dbo.UserRepresentante(Correo_Corporativo);
 IF OBJECT_ID(''dbo.RepresentanteGestor'',''U'') IS NULL
 CREATE TABLE dbo.RepresentanteGestor(
  RepresentanteId int NOT NULL, CodigoGestor varchar(6) NOT NULL, Activo bit NOT NULL DEFAULT(1),
  ModificadoPorId int NOT NULL, FechaModificacionUtc datetime2(3) NOT NULL DEFAULT(SYSUTCDATETIME()),
  CONSTRAINT PK_RepresentanteGestor PRIMARY KEY(RepresentanteId,CodigoGestor),
  CONSTRAINT FK_RepresentanteGestor_User FOREIGN KEY(RepresentanteId) REFERENCES dbo.UserRepresentante(RepresentanteId),
  CONSTRAINT FK_RepresentanteGestor_Actor FOREIGN KEY(ModificadoPorId) REFERENCES dbo.UserRepresentante(RepresentanteId),
  CONSTRAINT CK_RepresentanteGestor_Codigo CHECK(LEN(CodigoGestor)>0 AND CodigoGestor=LTRIM(RTRIM(CodigoGestor)))
 );
 IF OBJECT_ID(''dbo.GrupoRepresentante'',''U'') IS NULL
 CREATE TABLE dbo.GrupoRepresentante(
  GrupoId int IDENTITY NOT NULL CONSTRAINT PK_GrupoRepresentante PRIMARY KEY,
  Nombre nvarchar(100) NOT NULL, GrupoPadreId int NULL, Activo bit NOT NULL DEFAULT(1),
  ModificadoPorId int NOT NULL, FechaModificacionUtc datetime2(3) NOT NULL DEFAULT(SYSUTCDATETIME()),
  CONSTRAINT FK_GrupoRepresentante_Padre FOREIGN KEY(GrupoPadreId) REFERENCES dbo.GrupoRepresentante(GrupoId),
  CONSTRAINT FK_GrupoRepresentante_Actor FOREIGN KEY(ModificadoPorId) REFERENCES dbo.UserRepresentante(RepresentanteId),
  CONSTRAINT CK_GrupoRepresentante_Padre CHECK(GrupoPadreId IS NULL OR GrupoPadreId<>GrupoId),
  CONSTRAINT CK_GrupoRepresentante_Nombre CHECK(LEN(LTRIM(RTRIM(Nombre)))>0)
 );
 IF COL_LENGTH(''dbo.GrupoRepresentante'',''PuedeConsultarTodosClientes'') IS NULL
  ALTER TABLE dbo.GrupoRepresentante ADD PuedeConsultarTodosClientes bit NOT NULL CONSTRAINT DF_GrupoRepresentante_ConsultaGlobal DEFAULT(0) WITH VALUES;
 IF OBJECT_ID(''dbo.GrupoRepresentanteMiembro'',''U'') IS NULL
 CREATE TABLE dbo.GrupoRepresentanteMiembro(
  GrupoId int NOT NULL, RepresentanteId int NOT NULL, IncluyeDescendientes bit NOT NULL DEFAULT(0),
  Activo bit NOT NULL DEFAULT(1),
  ModificadoPorId int NOT NULL, FechaModificacionUtc datetime2(3) NOT NULL DEFAULT(SYSUTCDATETIME()),
  CONSTRAINT PK_GrupoRepresentanteMiembro PRIMARY KEY(GrupoId,RepresentanteId),
  CONSTRAINT FK_GrupoMiembro_Grupo FOREIGN KEY(GrupoId) REFERENCES dbo.GrupoRepresentante(GrupoId),
  CONSTRAINT FK_GrupoMiembro_User FOREIGN KEY(RepresentanteId) REFERENCES dbo.UserRepresentante(RepresentanteId),
  CONSTRAINT FK_GrupoMiembro_Actor FOREIGN KEY(ModificadoPorId) REFERENCES dbo.UserRepresentante(RepresentanteId)
 );
 IF OBJECT_ID(''dbo.RepresentantePerfilRenta'',''U'') IS NULL
 CREATE TABLE dbo.RepresentantePerfilRenta(
  RepresentanteId int NOT NULL, TipoRenta char(2) NOT NULL, EsAsesor bit NOT NULL DEFAULT(0), EsOperador bit NOT NULL DEFAULT(0),
  ModificadoPorId int NOT NULL, FechaModificacionUtc datetime2(3) NOT NULL DEFAULT(SYSUTCDATETIME()),
  CONSTRAINT PK_RepresentantePerfilRenta PRIMARY KEY(RepresentanteId,TipoRenta),
  CONSTRAINT CK_PerfilRenta_Tipo CHECK(TipoRenta IN (''RV'',''RF'')),
  CONSTRAINT FK_PerfilRenta_User FOREIGN KEY(RepresentanteId) REFERENCES dbo.UserRepresentante(RepresentanteId),
  CONSTRAINT FK_PerfilRenta_Actor FOREIGN KEY(ModificadoPorId) REFERENCES dbo.UserRepresentante(RepresentanteId)
 );
 IF OBJECT_ID(''dbo.ReglaResponsable'',''U'') IS NULL
 CREATE TABLE dbo.ReglaResponsable(
  ReglaId int IDENTITY NOT NULL CONSTRAINT PK_ReglaResponsable PRIMARY KEY,
  TitularRepresentanteId int NOT NULL, TipoRenta char(2) NOT NULL, Accion varchar(20) NOT NULL,
  ModoResolucion varchar(7) NOT NULL, Activo bit NOT NULL DEFAULT(1),
  ModificadoPorId int NOT NULL, FechaModificacionUtc datetime2(3) NOT NULL DEFAULT(SYSUTCDATETIME()),
  CONSTRAINT CK_ReglaResponsable_Renta CHECK(TipoRenta IN (''RV'',''RF'')),
  CONSTRAINT CK_ReglaResponsable_Accion CHECK(Accion IN (''ENVIO_ORDEN'',''ENVIO_OPERACION'')),
  CONSTRAINT CK_ReglaResponsable_Modo CHECK(ModoResolucion IN (''TITULAR'',''LISTA'')),
  CONSTRAINT FK_ReglaResponsable_Titular FOREIGN KEY(TitularRepresentanteId) REFERENCES dbo.UserRepresentante(RepresentanteId),
  CONSTRAINT FK_ReglaResponsable_Actor FOREIGN KEY(ModificadoPorId) REFERENCES dbo.UserRepresentante(RepresentanteId)
 );
 IF OBJECT_ID(''dbo.ReglaResponsableOpcion'',''U'') IS NULL
 CREATE TABLE dbo.ReglaResponsableOpcion(
  ReglaId int NOT NULL, ResponsableRepresentanteId int NOT NULL,
  CONSTRAINT PK_ReglaResponsableOpcion PRIMARY KEY(ReglaId,ResponsableRepresentanteId),
  CONSTRAINT FK_ReglaOpcion_Regla FOREIGN KEY(ReglaId) REFERENCES dbo.ReglaResponsable(ReglaId),
  CONSTRAINT FK_ReglaOpcion_User FOREIGN KEY(ResponsableRepresentanteId) REFERENCES dbo.UserRepresentante(RepresentanteId)
 );
 IF OBJECT_ID(''dbo.MotivoAusencia'',''U'') IS NULL
 CREATE TABLE dbo.MotivoAusencia(
  MotivoAusenciaId int IDENTITY NOT NULL CONSTRAINT PK_MotivoAusencia PRIMARY KEY,
  Codigo varchar(20) NOT NULL CONSTRAINT UQ_MotivoAusencia_Codigo UNIQUE, Nombre nvarchar(80) NOT NULL,
  Activo bit NOT NULL DEFAULT(1)
 );
 IF OBJECT_ID(''dbo.RepresentanteAusencia'',''U'') IS NULL
 CREATE TABLE dbo.RepresentanteAusencia(
  AusenciaId int IDENTITY NOT NULL CONSTRAINT PK_RepresentanteAusencia PRIMARY KEY,
  RepresentanteId int NOT NULL, MotivoAusenciaId int NOT NULL, DesdeUtc datetime2(3) NOT NULL, HastaUtc datetime2(3) NOT NULL,
  Cancelada bit NOT NULL DEFAULT(0),
  ModificadoPorId int NOT NULL, FechaModificacionUtc datetime2(3) NOT NULL DEFAULT(SYSUTCDATETIME()),
  CONSTRAINT CK_RepresentanteAusencia_Intervalo CHECK(HastaUtc>DesdeUtc),
  CONSTRAINT FK_Ausencia_User FOREIGN KEY(RepresentanteId) REFERENCES dbo.UserRepresentante(RepresentanteId),
  CONSTRAINT FK_Ausencia_Motivo FOREIGN KEY(MotivoAusenciaId) REFERENCES dbo.MotivoAusencia(MotivoAusenciaId),
  CONSTRAINT FK_Ausencia_Actor FOREIGN KEY(ModificadoPorId) REFERENCES dbo.UserRepresentante(RepresentanteId)
 );
 IF COL_LENGTH(''dbo.RepresentanteAusencia'',''Detalle'') IS NULL
  ALTER TABLE dbo.RepresentanteAusencia ADD Detalle nvarchar(500) NULL;
 -- No hay auditoria administrativa equivalente en el esquema/API inspeccionados.
 IF OBJECT_ID(''dbo.RepresentanteConfiguracionAuditoria'',''U'') IS NULL
 CREATE TABLE dbo.RepresentanteConfiguracionAuditoria(
  AuditoriaId bigint IDENTITY NOT NULL CONSTRAINT PK_RepresentanteConfiguracionAuditoria PRIMARY KEY,
  ActorRepresentanteId int NOT NULL, Entidad varchar(40) NOT NULL, Clave varchar(80) NOT NULL,
  AntesJson nvarchar(max) NULL, DespuesJson nvarchar(max) NOT NULL, FechaUtc datetime2(3) NOT NULL DEFAULT(SYSUTCDATETIME()),
  CONSTRAINT FK_RepresentanteAuditoria_Actor FOREIGN KEY(ActorRepresentanteId) REFERENCES dbo.UserRepresentante(RepresentanteId)
 );
 -- Activo habilita acciones dentro de la cartera; Master agrega solo consulta.
 DECLARE @TablaSimplificada sysname,@ColumnaSimplificada sysname,@DefaultSimplificado sysname,@EliminarSimplificado nvarchar(max);
 DECLARE columnas_simplificadas CURSOR LOCAL FAST_FORWARD FOR
 SELECT t,c FROM (VALUES
  (''UserRepresentante'',''PuedeCrearPropuestas''),(''UserRepresentante'',''PuedeMarcarIngresado''),(''UserRepresentante'',''VersionFila''),
  (''RepresentanteGestor'',''VersionFila''),(''GrupoRepresentante'',''VersionFila''),
  (''GrupoRepresentanteMiembro'',''VersionFila''),(''GrupoRepresentanteMiembro'',''PuedeCrearPropuesta''),(''GrupoRepresentanteMiembro'',''PuedeMarcarIngresado''),
  (''RepresentantePerfilRenta'',''VersionFila''),(''RepresentantePerfilRenta'',''HabilitadoEjecutar''),
  (''ReglaResponsable'',''VersionFila''),(''RepresentanteAusencia'',''VersionFila'')
 ) columnas(t,c);
 OPEN columnas_simplificadas;
 FETCH NEXT FROM columnas_simplificadas INTO @TablaSimplificada,@ColumnaSimplificada;
 WHILE @@FETCH_STATUS=0
 BEGIN
  IF COL_LENGTH(N''dbo.''+@TablaSimplificada,@ColumnaSimplificada) IS NOT NULL
  BEGIN
   SET @DefaultSimplificado=NULL;
   SELECT @DefaultSimplificado=d.name FROM sys.default_constraints d JOIN sys.columns c ON c.object_id=d.parent_object_id AND c.column_id=d.parent_column_id
   WHERE d.parent_object_id=OBJECT_ID(N''dbo.''+@TablaSimplificada) AND c.name=@ColumnaSimplificada;
   IF @DefaultSimplificado IS NOT NULL
   BEGIN
    SET @EliminarSimplificado=N''ALTER TABLE dbo.''+QUOTENAME(@TablaSimplificada)+N'' DROP CONSTRAINT ''+QUOTENAME(@DefaultSimplificado)+N'';'';
    EXEC sys.sp_executesql @EliminarSimplificado;
   END;
   SET @EliminarSimplificado=N''ALTER TABLE dbo.''+QUOTENAME(@TablaSimplificada)+N'' DROP COLUMN ''+QUOTENAME(@ColumnaSimplificada)+N'';'';
   EXEC sys.sp_executesql @EliminarSimplificado;
  END;
  FETCH NEXT FROM columnas_simplificadas INTO @TablaSimplificada,@ColumnaSimplificada;
 END;
 CLOSE columnas_simplificadas;
 DEALLOCATE columnas_simplificadas;
 IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(''dbo.ReglaResponsable'') AND name=''UX_ReglaResponsable_Vigente'')
  CREATE UNIQUE INDEX UX_ReglaResponsable_Vigente ON dbo.ReglaResponsable(TitularRepresentanteId,TipoRenta,Accion) WHERE Activo=1;
 IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(''dbo.RepresentanteGestor'') AND name=''IX_RepresentanteGestor_Codigo'')
  CREATE INDEX IX_RepresentanteGestor_Codigo ON dbo.RepresentanteGestor(CodigoGestor,Activo);
 IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(''dbo.GrupoRepresentanteMiembro'') AND name=''IX_GrupoMiembro_Representante'')
  CREATE INDEX IX_GrupoMiembro_Representante ON dbo.GrupoRepresentanteMiembro(RepresentanteId,Activo);
 IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(''dbo.GrupoRepresentante'') AND name=''IX_GrupoRepresentante_Padre'')
  CREATE INDEX IX_GrupoRepresentante_Padre ON dbo.GrupoRepresentante(GrupoPadreId,Activo);
 IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(''dbo.RepresentanteAusencia'') AND name=''IX_Ausencia_Disponibilidad'')
  CREATE INDEX IX_Ausencia_Disponibilidad ON dbo.RepresentanteAusencia(RepresentanteId,DesdeUtc,HastaUtc) INCLUDE(Cancelada);
 INSERT dbo.MotivoAusencia(Codigo,Nombre)
 SELECT s.Codigo,s.Nombre FROM (VALUES (''VACACIONES'',N''Vacaciones''),(''DESCANSO_MEDICO'',N''Descanso médico''),(''LICENCIA'',N''Licencia''),(''OTRO'',N''Otro'')) s(Codigo,Nombre)
 WHERE NOT EXISTS(SELECT 1 FROM dbo.MotivoAusencia m WITH(UPDLOCK,HOLDLOCK) WHERE m.Codigo=s.Codigo);

 IF COL_LENGTH(''dbo.Propuesta'',''CreadoPorRepresentanteId'') IS NULL ALTER TABLE dbo.Propuesta ADD CreadoPorRepresentanteId int NULL;
-- Un reintento conserva su solicitud; las propuestas historicas permanecen sin identificador.
IF COL_LENGTH(''dbo.Propuesta'',''SolicitudId'') IS NULL
 ALTER TABLE dbo.Propuesta ADD SolicitudId uniqueidentifier NULL;
IF COL_LENGTH(''dbo.Propuesta'',''SolicitudHuella'') IS NULL
 ALTER TABLE dbo.Propuesta ADD SolicitudHuella char(64) NULL;
IF EXISTS(SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID(''dbo.Propuesta'')
 AND (name=''SolicitudId'' AND (TYPE_NAME(user_type_id)<>''uniqueidentifier'' OR is_nullable=0)
   OR name=''SolicitudHuella'' AND (TYPE_NAME(user_type_id)<>''char'' OR max_length<>64 OR is_nullable=0)))
 THROW 51300,''Las columnas de solicitud tienen una definicion incompatible.'',1;
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(''dbo.Propuesta'') AND name=''UX_Propuesta_Solicitud'')
 EXEC(N''CREATE UNIQUE INDEX UX_Propuesta_Solicitud ON dbo.Propuesta(CreadoPorRepresentanteId,SolicitudId) WHERE SolicitudId IS NOT NULL;'');
IF OBJECT_ID(''dbo.CK_Propuesta_Solicitud'',''C'') IS NULL
 EXEC(N''ALTER TABLE dbo.Propuesta WITH CHECK ADD CONSTRAINT CK_Propuesta_Solicitud CHECK
 ((SolicitudId IS NULL AND SolicitudHuella IS NULL) OR
  (SolicitudId IS NOT NULL AND SolicitudId<>''''00000000-0000-0000-0000-000000000000'''' AND CreadoPorRepresentanteId IS NOT NULL AND SolicitudHuella IS NOT NULL));'');

 IF COL_LENGTH(''dbo.Propuesta'',''TitularRepresentanteId'') IS NULL ALTER TABLE dbo.Propuesta ADD TitularRepresentanteId int NULL;
 IF COL_LENGTH(''dbo.Propuesta'',''ResponsableOrdenRepresentanteId'') IS NULL ALTER TABLE dbo.Propuesta ADD ResponsableOrdenRepresentanteId int NULL;
 IF COL_LENGTH(''dbo.Propuesta'',''ResponsableOperacionRepresentanteId'') IS NULL ALTER TABLE dbo.Propuesta ADD ResponsableOperacionRepresentanteId int NULL;
 IF COL_LENGTH(''dbo.Propuesta'',''ReglaOrdenId'') IS NULL ALTER TABLE dbo.Propuesta ADD ReglaOrdenId int NULL;
 IF COL_LENGTH(''dbo.Propuesta'',''ReglaOperacionId'') IS NULL ALTER TABLE dbo.Propuesta ADD ReglaOperacionId int NULL;
 IF COL_LENGTH(''dbo.Propuesta'',''TipoRenta'') IS NULL ALTER TABLE dbo.Propuesta ADD TipoRenta char(2) NULL;
 IF COL_LENGTH(''dbo.Propuesta'',''ModalidadReferencia'') IS NULL ALTER TABLE dbo.Propuesta ADD ModalidadReferencia varchar(9) NULL;
 -- Retirar el correo duplicado de ejecucion en instalaciones anteriores.
 IF COL_LENGTH(''dbo.Propuesta'',''CorreoResponsableOperacion'') IS NOT NULL
 BEGIN
  IF OBJECT_ID(''dbo.CK_Propuesta_ResponsablesCompletos'',''C'') IS NOT NULL
   ALTER TABLE dbo.Propuesta DROP CONSTRAINT CK_Propuesta_ResponsablesCompletos;
  ALTER TABLE dbo.Propuesta DROP COLUMN CorreoResponsableOperacion;
 END;
 -- El ejecutor se identifica por ResponsableOperacionRepresentanteId; el nombre se consulta en UserRepresentante.
 IF COL_LENGTH(''dbo.Propuesta'',''NombreResponsableOperacion'') IS NOT NULL
 BEGIN
  IF OBJECT_ID(''dbo.CK_Propuesta_ResponsablesCompletos'',''C'') IS NOT NULL
   ALTER TABLE dbo.Propuesta DROP CONSTRAINT CK_Propuesta_ResponsablesCompletos;
  ALTER TABLE dbo.Propuesta DROP COLUMN NombreResponsableOperacion;
 END;
 IF COL_LENGTH(''dbo.Propuesta'',''IngresadoPorRepresentanteId'') IS NULL ALTER TABLE dbo.Propuesta ADD IngresadoPorRepresentanteId int NULL;
 IF COL_LENGTH(''dbo.Propuesta'',''FechaIngresoUtc'') IS NULL ALTER TABLE dbo.Propuesta ADD FechaIngresoUtc datetime2(3) NULL;
 DECLARE @campo sysname,@ref sysname,@sql nvarchar(max);
 DECLARE fk_cursor CURSOR LOCAL FAST_FORWARD FOR SELECT * FROM (VALUES
  (''CreadoPorRepresentanteId'',''UserRepresentante''),(''TitularRepresentanteId'',''UserRepresentante''),
  (''ResponsableOrdenRepresentanteId'',''UserRepresentante''),(''ResponsableOperacionRepresentanteId'',''UserRepresentante''),
  (''IngresadoPorRepresentanteId'',''UserRepresentante''),(''ReglaOrdenId'',''ReglaResponsable''),(''ReglaOperacionId'',''ReglaResponsable'')) f(campo,tabla);
 OPEN fk_cursor; FETCH NEXT FROM fk_cursor INTO @campo,@ref;
 WHILE @@FETCH_STATUS=0 BEGIN
  IF OBJECT_ID(''dbo.FK_Propuesta_''+@campo,''F'') IS NULL BEGIN
   SET @sql=N''ALTER TABLE dbo.Propuesta ADD CONSTRAINT ''+QUOTENAME(''FK_Propuesta_''+@campo)+N'' FOREIGN KEY(''+QUOTENAME(@campo)+N'') REFERENCES dbo.''+QUOTENAME(@ref)+N''(''+CASE WHEN @ref=''UserRepresentante'' THEN N''RepresentanteId'' ELSE N''ReglaId'' END+N'');'';
   EXEC sys.sp_executesql @sql;
  END;
  FETCH NEXT FROM fk_cursor INTO @campo,@ref;
 END;
 CLOSE fk_cursor; DEALLOCATE fk_cursor;
 IF OBJECT_ID(''dbo.CK_Propuesta_ReferenciaRenta'',''C'') IS NULL
 EXEC(N''ALTER TABLE dbo.Propuesta ADD CONSTRAINT CK_Propuesta_ReferenciaRenta CHECK
  ((TipoRenta IS NULL OR TipoRenta IN (''''RV'''',''''RF'''')) AND (ModalidadReferencia IS NULL OR ModalidadReferencia IN (''''Inmediata'''',''''Manual'''')));'');
 IF OBJECT_ID(''dbo.CK_Propuesta_ResponsablesCompletos'',''C'') IS NULL
 EXEC(N''ALTER TABLE dbo.Propuesta WITH CHECK ADD CONSTRAINT CK_Propuesta_ResponsablesCompletos CHECK
 ((TitularRepresentanteId IS NULL AND ResponsableOrdenRepresentanteId IS NULL AND ResponsableOperacionRepresentanteId IS NULL
   AND ReglaOrdenId IS NULL AND ReglaOperacionId IS NULL AND TipoRenta IS NULL AND ModalidadReferencia IS NULL)
  OR (CreadoPorRepresentanteId IS NOT NULL AND TitularRepresentanteId IS NOT NULL AND ResponsableOrdenRepresentanteId IS NOT NULL
   AND ResponsableOperacionRepresentanteId IS NOT NULL AND ReglaOrdenId IS NOT NULL AND ReglaOperacionId IS NOT NULL
   AND TipoRenta IS NOT NULL AND ModalidadReferencia IS NOT NULL));'');
 EXEC(N''CREATE OR ALTER TRIGGER dbo.TR_GrupoRepresentante_SinCiclos ON dbo.GrupoRepresentante AFTER INSERT,UPDATE AS
 BEGIN
  SET NOCOUNT ON;
  IF NOT UPDATE(GrupoPadreId) RETURN;
  DECLARE @ciclo int;
  ;WITH Ancestros AS (
   SELECT GrupoId Origen,GrupoPadreId Padre,CAST(''''|''''+CONVERT(varchar(12),GrupoId)+''''|'''' AS varchar(max)) Ruta,0 Nivel FROM inserted
   UNION ALL
   SELECT a.Origen,g.GrupoPadreId,a.Ruta+CONVERT(varchar(12),g.GrupoId)+''''|'''',a.Nivel+1
   FROM Ancestros a JOIN dbo.GrupoRepresentante g ON g.GrupoId=a.Padre
   WHERE a.Nivel<100 AND a.Ruta NOT LIKE ''''%|''''+CONVERT(varchar(12),g.GrupoId)+''''|%''''
  ) SELECT @ciclo=COUNT(*) FROM Ancestros WHERE Padre IS NOT NULL AND (Ruta LIKE ''''%|''''+CONVERT(varchar(12),Padre)+''''|%'''' OR Nivel=100)
   OPTION(MAXRECURSION 101);
  IF @ciclo>0 THROW 51102,''''La jerarquia contiene un ciclo o excede cien niveles.'''',1;
 END;'');
 COMMIT TRANSACTION;
END TRY
BEGIN CATCH
 IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
 THROW;
END CATCH;
');
END;
-- END ESQUEMA CONSOLIDADO
EXEC sys.sp_executesql N'SET NOCOUNT ON;
CREATE TABLE #Admins(Orden int PRIMARY KEY,Nombre nvarchar(1000),Dni varchar(100),Correo nvarchar(1000),Id int NULL,Crear bit NOT NULL DEFAULT(0));
INSERT #Admins(Orden,Nombre,Dni,Correo)
 SELECT CONVERT(int,j.[key]),a.Nombre,a.Dni,a.Correo FROM OPENJSON(@Lote,''$.AdministradoresIniciales'') j
 CROSS APPLY OPENJSON(j.value) WITH(Nombre nvarchar(1000),Dni varchar(100),Correo nvarchar(1000)) a;
IF EXISTS(SELECT 1 FROM #Admins WHERE NULLIF(LTRIM(RTRIM(Nombre)),N'''') IS NULL OR LEN(Nombre)>100
 OR Dni IS NULL OR LEN(Dni)<>8 OR Dni LIKE ''%[^0-9]%'' OR Correo IS NULL OR LEN(Correo)>100
 OR Correo<>LTRIM(RTRIM(Correo)) OR Correo LIKE N''% %'' OR Correo NOT LIKE N''_%@seminariosab.com.pe''
 OR LEN(Correo)-LEN(REPLACE(Correo,N''@'',N''''))<>1)
 OR EXISTS(SELECT Dni FROM #Admins GROUP BY Dni HAVING COUNT(*)>1)
 OR EXISTS(SELECT LOWER(Correo) FROM #Admins GROUP BY LOWER(Correo) HAVING COUNT(*)>1)
 THROW 51226,''Administradores iniciales invalidos o duplicados; revisar DNI y correo corporativo.'',1;
CREATE TABLE #P(Fila int PRIMARY KEY,Codigo varchar(100),DocumentoExcel varchar(100),Dni varchar(100),NombreExcel nvarchar(1000),Nombre nvarchar(1000),Correo nvarchar(1000),CorreoOrigen nvarchar(1000),CorreoAnterior nvarchar(1000),CorregirCorreo bit,Excluida bit,Motivo nvarchar(300),PendingData nvarchar(max),ConfirmarCero bit,SinCartera bit,Oficina nvarchar(100),Grupo nvarchar(100),Master bit,EsExterno bit,AsesorRv bit,AsesorRf bit,OperadorRv bit,OperadorRf bit,Gestores nvarchar(max),Reglas nvarchar(max));
INSERT #P SELECT * FROM OPENJSON(@Lote,''$.Personas'') WITH(
 Fila int,Codigo varchar(100) ''$.CodigoTrabajador'',DocumentoExcel varchar(100),Dni varchar(100),NombreExcel nvarchar(1000),Nombre nvarchar(1000),Correo nvarchar(1000),CorreoOrigen nvarchar(1000),CorreoAnterior nvarchar(1000),CorregirCorreo bit,Excluida bit,Motivo nvarchar(300),PendingData nvarchar(max) AS JSON,ConfirmarCero bit,SinCartera bit,Oficina nvarchar(100),Grupo nvarchar(100),Master bit,EsExterno bit,AsesorRv bit,AsesorRf bit,OperadorRv bit,OperadorRf bit,Gestores nvarchar(max) AS JSON,Reglas nvarchar(max) AS JSON);
CREATE TABLE #G(Orden int PRIMARY KEY,Nombre nvarchar(100) NOT NULL UNIQUE,Padre nvarchar(100),Global bit,Id int,IdPadre int);
INSERT #G(Orden,Nombre,Padre,Global) SELECT Orden,Nombre,Padre,[Global] FROM OPENJSON(@Lote,''$.Grupos'') WITH(Orden int,Nombre nvarchar(100),Padre nvarchar(100),[Global] bit);
CREATE TABLE #UG(Fila int,CodigoGestor varchar(100),PRIMARY KEY(Fila,CodigoGestor));
INSERT #UG SELECT p.Fila,j.value FROM #P p CROSS APPLY OPENJSON(p.Gestores) j WHERE p.Excluida=0;
CREATE TABLE #R(Codigo varchar(100),Renta char(2),Accion varchar(20),Modo varchar(7),Diferida bit,Opciones nvarchar(max),ReglaId int,PRIMARY KEY(Codigo,Renta,Accion));
INSERT #R(Codigo,Renta,Accion,Modo,Diferida,Opciones)
 SELECT p.Codigo,j.Renta,j.Accion,j.Modo,j.Diferida,j.Opciones FROM #P p CROSS APPLY OPENJSON(p.Reglas)
 WITH(Renta char(2),Accion varchar(20),Modo varchar(7),Diferida bit,Opciones nvarchar(max) AS JSON) j WHERE p.Excluida=0;
CREATE TABLE #O(Codigo varchar(100),Renta char(2),Accion varchar(20),Responsable varchar(100),PRIMARY KEY(Codigo,Renta,Accion,Responsable));
INSERT #O SELECT r.Codigo,r.Renta,r.Accion,j.value FROM #R r CROSS APPLY OPENJSON(r.Opciones) j;
IF NOT EXISTS(SELECT 1 FROM #P WHERE Excluida=0) OR NOT EXISTS(SELECT 1 FROM #G WHERE Nombre=N''Master'' AND Padre IS NULL AND [Global]=1)
 THROW 51205,''Lote vacio o sin jerarquia Master valida.'',1;
IF EXISTS(SELECT 1 FROM #P WHERE Excluida=1 AND NULLIF(LTRIM(RTRIM(Motivo)),N'''') IS NULL)
 THROW 51206,''Una exclusion no tiene motivo.'',1;
IF EXISTS(SELECT Codigo FROM #P WHERE Excluida=0 GROUP BY Codigo HAVING COUNT(*)>1)
 OR EXISTS(SELECT Dni FROM #P WHERE Excluida=0 GROUP BY Dni HAVING COUNT(*)>1)
 OR EXISTS(SELECT LOWER(Correo) FROM #P WHERE Excluida=0 GROUP BY LOWER(Correo) HAVING COUNT(*)>1)
 THROW 51207,''Identidades duplicadas en el lote.'',1;
IF EXISTS(SELECT 1 FROM #P WHERE Excluida=0 AND (LEN(Codigo)<>4 OR LEN(Dni)<>8 OR Dni LIKE ''%[^0-9]%''
 OR NULLIF(Nombre,N'''') IS NULL OR LEN(Nombre)>100 OR LEN(Correo)>100 OR Correo IS NULL
 OR Correo NOT LIKE N''%_@seminariosab.com.pe'' OR Correo LIKE N''%@%@%'' OR Correo LIKE N''% %'' OR Correo LIKE N''%''+NCHAR(9)+N''%''
 OR Correo LIKE N''%''+NCHAR(10)+N''%'' OR Correo LIKE N''%''+NCHAR(13)+N''%''))
 THROW 51208,''Datos obligatorios o correo corporativo invalidos en una fila incluida.'',1;
IF EXISTS(SELECT 1 FROM #P p WHERE p.Excluida=0 AND (p.DocumentoExcel<>p.Dni AND NOT(p.ConfirmarCero=1 AND LEN(p.DocumentoExcel)=7 AND ''0''+p.DocumentoExcel=p.Dni)))
 THROW 51209,''Documento Excel distinto del documento verificado.'',1;
IF EXISTS(SELECT 1 FROM #G g LEFT JOIN #G parent ON parent.Nombre=g.Padre WHERE (g.Padre IS NOT NULL AND (parent.Orden IS NULL OR parent.Orden>=g.Orden)) OR (g.Padre IS NULL AND g.Nombre<>N''Master'') OR (g.[Global]=1 AND g.Nombre<>N''Master''))
 THROW 51210,''Jerarquia incompleta, con ciclos o consulta global no prevista.'',1;
IF EXISTS(SELECT 1 FROM #P p WHERE p.Excluida=0 AND NOT EXISTS(SELECT 1 FROM #G g WHERE g.Nombre=COALESCE(NULLIF(p.Grupo,N''''),p.Oficina)
 AND (NULLIF(p.Grupo,N'''') IS NULL AND g.Padre=N''Master'' OR NULLIF(p.Grupo,N'''') IS NOT NULL AND g.Padre=p.Oficina)))
 THROW 51210,''Oficina/subgrupo no coincide con la jerarquia del lote.'',1;
IF EXISTS(SELECT 1 FROM #P p WHERE p.Excluida=0 AND (SELECT COUNT(*) FROM #R r WHERE r.Codigo=p.Codigo)<>4)
 OR EXISTS(SELECT 1 FROM #R WHERE Renta NOT IN(''RV'',''RF'') OR Accion NOT IN(''ENVIO_ORDEN'',''ENVIO_OPERACION'') OR Modo NOT IN(''TITULAR'',''LISTA''))
 OR EXISTS(SELECT 1 FROM #R r WHERE NOT EXISTS(SELECT 1 FROM #O o WHERE o.Codigo=r.Codigo AND o.Renta=r.Renta AND o.Accion=r.Accion)
 OR r.Modo=''TITULAR'' AND ((SELECT COUNT(*) FROM #O o WHERE o.Codigo=r.Codigo AND o.Renta=r.Renta AND o.Accion=r.Accion)<>1
 OR NOT EXISTS(SELECT 1 FROM #O o WHERE o.Codigo=r.Codigo AND o.Renta=r.Renta AND o.Accion=r.Accion AND o.Responsable=r.Codigo)))
 OR EXISTS(SELECT 1 FROM #O o WHERE NOT EXISTS(SELECT 1 FROM #P p WHERE p.Codigo=o.Responsable))
 OR EXISTS(SELECT 1 FROM #R r WHERE r.Diferida<>CONVERT(bit,CASE WHEN EXISTS(SELECT 1 FROM #O o JOIN #P p ON p.Codigo=o.Responsable WHERE o.Codigo=r.Codigo AND o.Renta=r.Renta AND o.Accion=r.Accion AND p.Excluida=1) THEN 1 ELSE 0 END))
 THROW 51211,''Reglas incompletas o alternativas distintas del lote verificado.'',1;

CREATE TABLE #S(Codigo varchar(4),Dni varchar(15),Tipo char(2),Correo nvarchar(1000),Nombre nvarchar(1000),ControlEnNombre bit);
CREATE TABLE #Catalogo(Codigo varchar(6) PRIMARY KEY);
CREATE TABLE #ClientesGestor(Codigo varchar(6) PRIMARY KEY,ClientesActivos bigint NOT NULL);
CREATE TABLE #Referencias(Codigo varchar(100),Cosabcli varchar(6),PRIMARY KEY(Codigo,Cosabcli));
CREATE TABLE #Legado(Id int,Codigo varchar(6),PRIMARY KEY(Id,Codigo));
DECLARE @sourceSql nvarchar(max)=N''
 INSERT #S SELECT s.codper,TRIM(@ws FROM s.nudocide),s.tidocide,TRIM(@ws FROM s.email),
 CONCAT(TRIM(@ws FROM s.apepat),CASE WHEN NULLIF(TRIM(@ws FROM s.apemat),'''''''') IS NULL THEN '''''''' ELSE '''' ''''+TRIM(@ws FROM s.apemat) END,CASE WHEN NULLIF(TRIM(@ws FROM s.nombre),'''''''') IS NULL THEN '''''''' ELSE '''' ''''+TRIM(@ws FROM s.nombre) END),
 CONVERT(bit,CASE WHEN CHARINDEX(CHAR(13),s.nombre)>0 OR CHARINDEX(CHAR(10),s.nombre)>0 OR CHARINDEX(CHAR(9),s.nombre)>0 THEN 1 ELSE 0 END)
 FROM ''+QUOTENAME(@Origen)+N''.dbo.sab_personal s WITH(HOLDLOCK) WHERE EXISTS(SELECT 1 FROM #P p WHERE p.Codigo=s.codper);
 INSERT #Catalogo SELECT DISTINCT RTRIM(gestor) FROM ''+QUOTENAME(@Origen)+N''.dbo.gestor WITH(HOLDLOCK) WHERE estado<>''''9'''';
 INSERT #ClientesGestor SELECT RTRIM(c.gestor),COUNT_BIG(*) FROM ''+QUOTENAME(@Origen)+N''.dbo.clientes c WITH(HOLDLOCK)
 WHERE c.estado<>''''9'''' AND EXISTS(SELECT 1 FROM #UG g WHERE g.CodigoGestor=c.gestor) GROUP BY RTRIM(c.gestor);
 INSERT #Referencias SELECT DISTINCT p.Codigo,c.cosabcli FROM #P p JOIN ''+QUOTENAME(@Origen)+N''.dbo.clientes c WITH(HOLDLOCK) ON c.tidocide=''''02'''' AND c.nudocide=p.Dni WHERE p.Excluida=0;
 IF @conservar=1 INSERT #Legado SELECT DISTINCT u.RepresentanteId,RTRIM(c.gestor) FROM dbo.UserRepresentante u WITH(HOLDLOCK)
 JOIN dbo.CodeRepresentante cr WITH(HOLDLOCK) ON cr.RepresentanteId=u.RepresentanteId JOIN ''+QUOTENAME(@Origen)+N''.dbo.clientes c WITH(HOLDLOCK) ON c.cosabcli=cr.Cosabcli
 WHERE NULLIF(LTRIM(RTRIM(c.gestor)),'''''''') IS NOT NULL AND NOT EXISTS(SELECT 1 FROM #P p WHERE p.Dni=u.Dni OR NULLIF(p.Codigo,'''''''')=u.CodigoTrabajador);'';
-- La columna CodigoTrabajador puede no existir todavia en una vista previa sobre la base original.
IF COL_LENGTH(''dbo.UserRepresentante'',''CodigoTrabajador'') IS NULL SET @sourceSql=REPLACE(@sourceSql,N'' OR NULLIF(p.Codigo,'''''''')=u.CodigoTrabajador'',N'''');
-- Mismos caracteres de borde que String.Trim del analizador; no modifica OPERSAB ni recorta controles interiores.
DECLARE @ws nvarchar(40)=NCHAR(9)+NCHAR(10)+NCHAR(11)+NCHAR(12)+NCHAR(13)+NCHAR(32)+NCHAR(133)+NCHAR(160)+NCHAR(5760)+NCHAR(8192)+NCHAR(8193)+NCHAR(8194)+NCHAR(8195)+NCHAR(8196)+NCHAR(8197)+NCHAR(8198)+NCHAR(8199)+NCHAR(8200)+NCHAR(8201)+NCHAR(8202)+NCHAR(8232)+NCHAR(8233)+NCHAR(8239)+NCHAR(8287)+NCHAR(12288);
EXEC sys.sp_executesql @sourceSql,N''@conservar bit,@ws nvarchar(40)'',@Conservar,@ws;
IF EXISTS(SELECT 1 FROM #P p WHERE p.Excluida=0 AND (SELECT COUNT(*) FROM #S s WHERE s.Codigo=p.Codigo)<>1)
 OR EXISTS(SELECT 1 FROM #P p JOIN #S s ON s.Codigo=p.Codigo WHERE p.Excluida=0 AND (ISNULL(s.Tipo,'''')<>''02'' OR ISNULL(s.Dni,'''')<>p.Dni
 OR ISNULL(s.Correo,N'''') COLLATE Latin1_General_100_CI_AS<>ISNULL(p.CorreoOrigen,N'''') COLLATE Latin1_General_100_CI_AS
 OR s.Nombre COLLATE Latin1_General_100_CI_AS<>p.Nombre COLLATE Latin1_General_100_CI_AS))
 THROW 51212,''Personal OPERSAB cambio o no coincide con codigo/DNI/nombre/correo revisados. Regenere el lote.'',1;
CREATE TABLE #ConflictosGestor(Origen varchar(30),Fila int,RepresentanteId int,Nombre nvarchar(1000),CodigoGestor varchar(100),Resultado varchar(40));
INSERT #ConflictosGestor
 SELECT ''EXCEL'',p.Fila,NULL,p.Nombre,g.CodigoGestor,''FUERA_DEL_CATALOGO_ACTIVO''
 FROM #UG g JOIN #P p ON p.Fila=g.Fila LEFT JOIN #Catalogo c ON c.Codigo=g.CodigoGestor WHERE c.Codigo IS NULL OR LEN(g.CodigoGestor)>6
 UNION ALL
 SELECT ''CARTERA_FUERA_EXCEL'',NULL,l.Id,u.Nombre,l.Codigo,''FUERA_DEL_CATALOGO_ACTIVO''
 FROM #Legado l JOIN dbo.UserRepresentante u ON u.RepresentanteId=l.Id LEFT JOIN #Catalogo c ON c.Codigo=l.Codigo WHERE c.Codigo IS NULL
 UNION ALL
 SELECT ''EXCEL'',p.Fila,NULL,p.Nombre,NULL,''CARTERA_SIN_GESTOR_EN_LOTE''
 FROM #P p WHERE p.Excluida=0 AND p.SinCartera=0 AND NOT EXISTS(SELECT 1 FROM #UG g WHERE g.Fila=p.Fila);
IF EXISTS(SELECT 1 FROM #ConflictosGestor)
BEGIN
 SELECT Origen,Fila,RepresentanteId,Nombre,CodigoGestor,Resultado FROM #ConflictosGestor ORDER BY Origen,Fila,RepresentanteId,CodigoGestor;
 DECLARE @detalleGestor nvarchar(max),@errorGestor nvarchar(2048);
 SELECT @detalleGestor=STRING_AGG(CONVERT(nvarchar(max),CONCAT(Nombre,N'' ['',Origen,N'', '',CASE WHEN RepresentanteId IS NULL THEN N''fila '' ELSE N''ID '' END,COALESCE(RepresentanteId,Fila),N'']: '',COALESCE(CodigoGestor,N''sin gestor''))),N''; '')
 FROM (SELECT TOP(3) * FROM #ConflictosGestor ORDER BY Origen,Fila,RepresentanteId,CodigoGestor) d;
 SET @errorGestor=CONCAT(N''Gestor inexistente/inactivo o cartera no confirmada. '',LEFT(@detalleGestor,1750),N''. Revise el listado de conflictos; no se aplica ninguna fila.'');
 THROW 51213,@errorGestor,1;
END;

CREATE TABLE #U(Id int PRIMARY KEY,Nombre nvarchar(1000),Dni varchar(100),Correo nvarchar(1000),Codigo varchar(100),Activo bit,Admin bit);
DECLARE @read nvarchar(max)=N''INSERT #U SELECT RepresentanteId,Nombre,Dni,LTRIM(RTRIM(Correo_Corporativo)),''
 +CASE WHEN COL_LENGTH(''dbo.UserRepresentante'',''CodigoTrabajador'') IS NULL THEN N''CAST(NULL AS varchar(4))'' ELSE N''CodigoTrabajador'' END+N'',''
 +CASE WHEN COL_LENGTH(''dbo.UserRepresentante'',''Activo'') IS NULL THEN N''CAST(1 AS bit)'' ELSE N''Activo'' END+N'',''
 +CASE WHEN COL_LENGTH(''dbo.UserRepresentante'',''EsAdmin'') IS NOT NULL THEN N''EsAdmin'' WHEN COL_LENGTH(''dbo.UserRepresentante'',''EsAdministradorRepresentantes'') IS NOT NULL THEN N''EsAdministradorRepresentantes'' ELSE N''CAST(0 AS bit)'' END+N'' FROM dbo.UserRepresentante WITH(HOLDLOCK);'';
EXEC sys.sp_executesql @read;
IF EXISTS(SELECT Dni FROM #U GROUP BY Dni HAVING COUNT(*)>1) OR EXISTS(SELECT LOWER(Correo) FROM #U GROUP BY LOWER(Correo) HAVING COUNT(*)>1)
 THROW 51214,''Hay DNI/correos duplicados en usuarios existentes; no se fusionan ni se eliminan.'',1;
CREATE TABLE #Mapa(Codigo varchar(100) PRIMARY KEY,Fila int,Id int,Nuevo bit,CorregirCorreo bit,CorreoAnterior nvarchar(1000));
INSERT #Mapa
 SELECT p.Codigo,p.Fila,COALESCE(u.Id,-p.Fila),CONVERT(bit,CASE WHEN u.Id IS NULL THEN 1 ELSE 0 END),
 CONVERT(bit,CASE WHEN u.Id IS NOT NULL AND LOWER(u.Correo)<>LOWER(p.Correo) THEN 1 ELSE 0 END),u.Correo
 FROM #P p OUTER APPLY(SELECT MIN(Id) Id,COUNT(*) Cantidad FROM #U u WHERE u.Dni=p.Dni OR LOWER(u.Correo)=LOWER(p.Correo) OR NULLIF(u.Codigo,'''')=p.Codigo) match
 LEFT JOIN #U u ON u.Id=match.Id WHERE p.Excluida=0;
CREATE TABLE #ConflictosIdentidad(Fila int,Nombre nvarchar(1000),RepresentanteId int,Motivo varchar(60),DniActual varchar(100),DniEsperado varchar(100),CorreoActual nvarchar(1000),CorreoEsperado nvarchar(1000),CodigoActual varchar(100),CodigoEsperado varchar(100),Activo bit);
INSERT #ConflictosIdentidad
 SELECT p.Fila,p.Nombre,u.Id,r.Motivo,u.Dni,p.Dni,u.Correo,p.Correo,u.Codigo,p.Codigo,u.Activo
 FROM #P p JOIN #U u ON u.Dni=p.Dni OR LOWER(u.Correo)=LOWER(p.Correo) OR NULLIF(u.Codigo,'''')=p.Codigo
 CROSS APPLY(SELECT COUNT(*) Cantidad FROM #U v WHERE v.Dni=p.Dni OR LOWER(v.Correo)=LOWER(p.Correo) OR NULLIF(v.Codigo,'''')=p.Codigo) matches
 CROSS APPLY(VALUES
  (''DNI_DISTINTO'',CASE WHEN u.Dni<>p.Dni THEN 1 ELSE 0 END),
  (''USUARIO_INACTIVO'',CASE WHEN u.Activo=0 THEN 1 ELSE 0 END),
  (''CODIGO_TRABAJADOR_DISTINTO'',CASE WHEN NULLIF(u.Codigo,'''') IS NOT NULL AND u.Codigo<>p.Codigo THEN 1 ELSE 0 END),
  (''CORREO_DISTINTO_NO_AUTORIZADO'',CASE WHEN LOWER(u.Correo)<>LOWER(p.Correo) AND p.CorregirCorreo=0 THEN 1 ELSE 0 END),
  (''CORREO_CAMBIO_DESPUES_DEL_LOTE'',CASE WHEN LOWER(u.Correo)<>LOWER(p.Correo) AND p.CorregirCorreo=1 AND LOWER(u.Correo)<>LOWER(p.CorreoAnterior) THEN 1 ELSE 0 END),
  (''VARIOS_USUARIOS_COINCIDEN'',CASE WHEN matches.Cantidad>1 THEN 1 ELSE 0 END)
 ) r(Motivo,Conflicto) WHERE p.Excluida=0 AND r.Conflicto=1;
IF EXISTS(SELECT 1 FROM #ConflictosIdentidad)
BEGIN
 SELECT * FROM #ConflictosIdentidad ORDER BY Fila,RepresentanteId,Motivo;
 DECLARE @detalleIdentidad nvarchar(max),@errorIdentidad nvarchar(2048);
 SELECT @detalleIdentidad=STRING_AGG(CONVERT(nvarchar(max),CONCAT(Nombre,N'' [ID '',RepresentanteId,N'']: '',Motivo,
  CASE WHEN Motivo LIKE ''CORREO%'' THEN CONCAT(N'' (actual: '',CorreoActual,N''; esperado: '',CorreoEsperado,N'')'') ELSE N'''' END)),N''; '')
 FROM (SELECT TOP(3) * FROM #ConflictosIdentidad ORDER BY Fila,RepresentanteId,Motivo) d;
 SET @errorIdentidad=CONCAT(N''Identidad, correo o disponibilidad incompatible. '',LEFT(@detalleIdentidad,1750),N''. Revise el listado; no se aplica ninguna fila.'');
 THROW 51215,@errorIdentidad,1;
END;
DECLARE @ActorInicial bit=0,@DniActor varchar(8)=NULL;
-- Las cuentas administrativas son adicionales al Excel y nunca se concilian solo por nombre.
IF EXISTS(SELECT 1 FROM #Admins a JOIN #U u ON u.Dni=a.Dni OR LOWER(u.Correo)=LOWER(a.Correo)
 WHERE u.Dni<>a.Dni OR LOWER(u.Correo)<>LOWER(a.Correo) OR u.Activo=0)
 OR EXISTS(SELECT 1 FROM #Admins a JOIN #P p ON p.Dni=a.Dni OR LOWER(p.Correo)=LOWER(a.Correo)
 WHERE p.Dni<>a.Dni OR LOWER(p.Correo)<>LOWER(a.Correo) OR p.Excluida=1)
 THROW 51227,''DNI/correo o estado incompatible con los administradores solicitados. No se fusionan ni reemplazan cuentas.'',1;
UPDATE a SET Id=u.Id FROM #Admins a JOIN #U u ON u.Dni=a.Dni AND LOWER(u.Correo)=LOWER(a.Correo);
UPDATE a SET Crear=1 FROM #Admins a WHERE a.Id IS NULL AND NOT EXISTS(SELECT 1 FROM #P p WHERE p.Excluida=0 AND p.Dni=a.Dni);
IF @Actor IS NULL SELECT @Actor=Id FROM #U WHERE Dni=@PrimerDni AND Activo=1;
IF @Actor IS NOT NULL
BEGIN
 IF NOT EXISTS(SELECT 1 FROM #U WHERE Id=@Actor AND Activo=1) THROW 51216,''Actor inexistente/inactivo. Para una base nueva indique Actor=NULL y el DNI del primer administrador.'',1;
 SELECT @DniActor=Dni FROM #U WHERE Id=@Actor;
END
ELSE SET @DniActor=@PrimerDni;
IF NOT EXISTS(SELECT 1 FROM #U WHERE Id=@Actor AND Activo=1 AND Admin=1)
BEGIN
 IF EXISTS(SELECT 1 FROM #U WHERE Activo=1 AND Admin=1) OR @PrimerDni IS NULL OR @DniActor<>@PrimerDni
  OR (NOT EXISTS(SELECT 1 FROM #U WHERE Dni=@PrimerDni AND Activo=1) AND NOT EXISTS(SELECT 1 FROM #P WHERE Excluida=0 AND Dni=@PrimerDni)
      AND NOT EXISTS(SELECT 1 FROM #Admins WHERE Dni=@PrimerDni))
  THROW 51217,''Actor sin permiso administrativo. El primer administrador requiere DNI explicito y ausencia de otro administrador activo.'',1;
 SET @ActorInicial=1;
END;

CREATE TABLE #CG(Id int PRIMARY KEY,Nombre nvarchar(100),Padre int,Activo bit,Global bit);
CREATE TABLE #CM(Grupo int,Id int,Activo bit,Descendientes bit,PRIMARY KEY(Grupo,Id));
CREATE TABLE #CA(Id int,Codigo varchar(6),Activo bit,PRIMARY KEY(Id,Codigo));
CREATE TABLE #CP(Id int,Renta char(2),Asesor bit,Operador bit,PRIMARY KEY(Id,Renta));
CREATE TABLE #CR(Id int PRIMARY KEY,Titular int,Renta char(2),Accion varchar(20),Modo varchar(7));
CREATE TABLE #CO(Regla int,Id int,PRIMARY KEY(Regla,Id));
IF OBJECT_ID(''dbo.GrupoRepresentante'',''U'') IS NOT NULL
BEGIN
 SET @read=N''INSERT #CG SELECT GrupoId,Nombre,GrupoPadreId,Activo,''+CASE WHEN COL_LENGTH(''dbo.GrupoRepresentante'',''PuedeConsultarTodosClientes'') IS NULL THEN N''CAST(0 AS bit)'' ELSE N''PuedeConsultarTodosClientes'' END+N'' FROM dbo.GrupoRepresentante WITH(HOLDLOCK);'';
 EXEC sys.sp_executesql @read;
END;
IF OBJECT_ID(''dbo.GrupoRepresentanteMiembro'',''U'') IS NOT NULL EXEC(N''INSERT #CM SELECT GrupoId,RepresentanteId,Activo,IncluyeDescendientes FROM dbo.GrupoRepresentanteMiembro WITH(HOLDLOCK);'');
IF OBJECT_ID(''dbo.RepresentanteGestor'',''U'') IS NOT NULL EXEC(N''INSERT #CA SELECT RepresentanteId,CodigoGestor,Activo FROM dbo.RepresentanteGestor WITH(HOLDLOCK);'');
IF OBJECT_ID(''dbo.RepresentantePerfilRenta'',''U'') IS NOT NULL EXEC(N''INSERT #CP SELECT RepresentanteId,TipoRenta,EsAsesor,EsOperador FROM dbo.RepresentantePerfilRenta WITH(HOLDLOCK);'');
IF OBJECT_ID(''dbo.ReglaResponsable'',''U'') IS NOT NULL EXEC(N''INSERT #CR SELECT ReglaId,TitularRepresentanteId,TipoRenta,Accion,ModoResolucion FROM dbo.ReglaResponsable WITH(HOLDLOCK) WHERE Activo=1;'');
IF OBJECT_ID(''dbo.ReglaResponsableOpcion'',''U'') IS NOT NULL EXEC(N''INSERT #CO SELECT ReglaId,ResponsableRepresentanteId FROM dbo.ReglaResponsableOpcion WITH(HOLDLOCK);'');
IF EXISTS(SELECT Nombre FROM #CG WHERE Nombre IN(SELECT Nombre FROM #G) GROUP BY Nombre HAVING COUNT(*)>1)
 THROW 51218,''Nombre de grupo existente ambiguo.'',1;
UPDATE g SET Id=COALESCE(c.Id,-g.Orden-1) FROM #G g LEFT JOIN #CG c ON c.Nombre=g.Nombre;
UPDATE g SET IdPadre=p.Id FROM #G g LEFT JOIN #G p ON p.Nombre=g.Padre;
IF EXISTS(SELECT 1 FROM #G g JOIN #CG c ON c.Nombre=g.Nombre WHERE c.Activo=0 OR (c.Padre IS NOT NULL AND (g.IdPadre IS NULL OR c.Padre<>g.IdPadre)) OR c.Global=1 AND g.Global=0)
 OR EXISTS(SELECT 1 FROM #CG g JOIN #CM m ON m.Grupo=g.Id WHERE g.Nombre=N''Master'' AND m.Activo=1 AND g.Global=0
 AND NOT EXISTS(SELECT 1 FROM #P p JOIN #Mapa x ON x.Codigo=p.Codigo WHERE p.Master=1 AND p.Excluida=0 AND x.Id=m.Id))
 THROW 51219,''Grupo inactivo, padre incompatible o integrantes Master no previstos.'',1;
CREATE TABLE #Miembros(GrupoNombre nvarchar(100),Codigo varchar(100),Descendientes bit,PRIMARY KEY(GrupoNombre,Codigo));
INSERT #Miembros SELECT COALESCE(NULLIF(Grupo,N''''),Oficina),Codigo,0 FROM #P WHERE Excluida=0;
INSERT #Miembros SELECT N''Master'',Codigo,1 FROM #P WHERE Excluida=0 AND Master=1;
IF EXISTS(SELECT 1 FROM #Miembros m JOIN #G g ON g.Nombre=m.GrupoNombre JOIN #Mapa u ON u.Codigo=m.Codigo JOIN #CM c ON c.Grupo=g.Id AND c.Id=u.Id WHERE c.Activo=0)
 OR EXISTS(SELECT 1 FROM #UG g JOIN #Mapa u ON u.Fila=g.Fila JOIN #CA c ON c.Id=u.Id AND c.Codigo=g.CodigoGestor WHERE c.Activo=0)
 OR EXISTS(SELECT 1 FROM #Legado l JOIN #CA c ON c.Id=l.Id AND c.Codigo=l.Codigo WHERE c.Activo=0)
 THROW 51220,''Hay membresias o asignaciones desactivadas; no se reactivan.'',1;
IF EXISTS(SELECT 1 FROM #P p JOIN #Mapa m ON m.Codigo=p.Codigo JOIN #CP c ON c.Id=m.Id
 WHERE (c.Renta=''RV'' AND (c.Asesor<>p.AsesorRv OR c.Operador<>p.OperadorRv)) OR (c.Renta=''RF'' AND (c.Asesor<>p.AsesorRf OR c.Operador<>p.OperadorRf)))
 THROW 51221,''Perfil descriptivo existente distinto; revisar antes de reemplazarlo.'',1;
UPDATE r SET ReglaId=c.Id FROM #R r JOIN #Mapa m ON m.Codigo=r.Codigo JOIN #CR c ON c.Titular=m.Id AND c.Renta=r.Renta AND c.Accion=r.Accion;
IF EXISTS(SELECT 1 FROM #R r JOIN #CR c ON c.Id=r.ReglaId WHERE r.Diferida=1 OR c.Modo<>r.Modo
 OR r.Modo=''TITULAR'' AND EXISTS(SELECT 1 FROM #CO o WHERE o.Regla=c.Id)
 OR r.Modo=''LISTA'' AND (EXISTS(SELECT o.Id FROM #CO o WHERE o.Regla=c.Id EXCEPT SELECT m.Id FROM #O o JOIN #Mapa m ON m.Codigo=o.Responsable WHERE o.Codigo=r.Codigo AND o.Renta=r.Renta AND o.Accion=r.Accion)
 OR EXISTS(SELECT m.Id FROM #O o JOIN #Mapa m ON m.Codigo=o.Responsable WHERE o.Codigo=r.Codigo AND o.Renta=r.Renta AND o.Accion=r.Accion EXCEPT SELECT o.Id FROM #CO o WHERE o.Regla=c.Id)))
 THROW 51222,''Una regla existente es incompatible o debe quedar pendiente; no se recortan listas ni se sobrescriben reglas.'',1;

-- Previsualizacion estricta: no escribe ni consume identidades de las tablas permanentes.
SELECT a.Nombre,a.Dni,a.Correo,a.Id RepresentanteId,
 CASE WHEN a.Crear=1 THEN ''ALTA_ADMINISTRADOR'' WHEN u.Admin=1 THEN ''YA_ES_ADMINISTRADOR''
 WHEN u.Id IS NOT NULL THEN ''ACTIVAR_ESADMIN'' ELSE ''ALTA_EN_LOTE_Y_ESADMIN'' END Resultado
 FROM #Admins a LEFT JOIN #U u ON u.Id=a.Id ORDER BY a.Orden;
SELECT CASE WHEN @Aplicar=1 THEN ''APLICAR'' ELSE ''REVISION_SIN_CAMBIOS'' END Modo,JSON_VALUE(@Lote,''$.Fingerprint'') Huella,
 (SELECT COUNT(*) FROM #Mapa) PersonasIncluidas,(SELECT COUNT(*) FROM #Mapa WHERE Nuevo=1) Altas,
 (SELECT COUNT(*) FROM #Mapa WHERE CorregirCorreo=1) CorreosACorregir,(SELECT COUNT(*) FROM #UG) AsignacionesGestorExcel,
 (SELECT COUNT(*) FROM #Legado) AsignacionesLegadasFueraExcel,(SELECT COUNT(*) FROM #G) Grupos,
 (SELECT COUNT(*)*2 FROM #Mapa) Perfiles,(SELECT COUNT(*) FROM #R WHERE Diferida=0) Reglas,
 (SELECT COUNT(*) FROM #P WHERE Excluida=1) PendientesDeclarados,@Actor ActorActual,@ActorInicial ProvisionarPrimerAdministrador,
 CONVERT(bit,CASE WHEN EXISTS(SELECT 1 FROM sys.symmetric_keys WHERE name=''DATAWEB_KEY'') AND EXISTS(SELECT 1 FROM sys.certificates WHERE name=''DATAWEB_CERTIFICATE'') THEN 1 ELSE 0 END) ClavesCifradoDisponibles;
SELECT p.Fila,p.NombreExcel,p.Codigo,p.Dni,p.Correo,m.Id RepresentanteId,
 CASE WHEN m.Nuevo=1 THEN ''ALTA_USUARIO_DATAWEB'' WHEN m.CorregirCorreo=1 THEN ''CORREGIR_CORREO_USUARIO'' ELSE ''USUARIO_EXISTENTE'' END Resultado,
 CASE WHEN EXISTS(SELECT 1 FROM #UG g WHERE g.Fila=p.Fila) THEN ''GESTORES_VERIFICADOS'' ELSE ''SIN_GESTORES_CONFIRMADO'' END EstadoGestores,
 (SELECT STRING_AGG(CONVERT(varchar(max),g.CodigoGestor),'', '') WITHIN GROUP(ORDER BY g.CodigoGestor) FROM #UG g WHERE g.Fila=p.Fila) Gestores,
 (SELECT COALESCE(SUM(c.ClientesActivos),0) FROM #UG g JOIN #ClientesGestor c ON c.Codigo=g.CodigoGestor WHERE g.Fila=p.Fila) ClientesActivosPorGestores,
 (SELECT COUNT(*) FROM #Referencias r WHERE r.Codigo=p.Codigo) ReferenciasPersonalesClientes
 FROM #P p JOIN #Mapa m ON m.Codigo=p.Codigo ORDER BY p.Fila;
SELECT Fila,NombreExcel,JSON_VALUE(PendingData,''$.CodigoTrabajador'') CodigoTrabajador,JSON_VALUE(PendingData,''$.Dni'') Dni,JSON_VALUE(PendingData,''$.CorreoCorporativo'') CorreoCorporativo,Motivo FROM #P WHERE Excluida=1 ORDER BY Fila;
SELECT u.Id RepresentanteId,u.Nombre,''FUERA_DEL_EXCEL_SE_CONSERVA'' Resultado,l.Codigo GestorLegado FROM #U u LEFT JOIN #Legado l ON l.Id=u.Id WHERE NOT EXISTS(SELECT 1 FROM #P p WHERE p.Dni=u.Dni OR NULLIF(p.Codigo,'''')=u.Codigo) ORDER BY u.Id;
SELECT Codigo,Renta,Accion,''REGLA_PENDIENTE_COMPLETA'' Resultado FROM #R WHERE Diferida=1;
SELECT Codigo,Nombre,''CONTROL_EN_NOMBRE_OPERSAB_REVISAR_FUENTE'' Observacion FROM #S WHERE ControlEnNombre=1;
IF @Aplicar=1 EXEC sys.sp_executesql N''SET NOCOUNT ON;
IF (EXISTS(SELECT 1 FROM #Mapa WHERE Nuevo=1) OR EXISTS(SELECT 1 FROM #Admins WHERE Crear=1)) AND
 (NOT EXISTS(SELECT 1 FROM sys.symmetric_keys WHERE name=''''DATAWEB_KEY'''') OR NOT EXISTS(SELECT 1 FROM sys.certificates WHERE name=''''DATAWEB_CERTIFICATE'''') OR OBJECT_ID(''''dbo.usp_EncryptText'''',''''P'''') IS NULL)
 THROW 51223,''''Faltan las claves/procedimiento de cifrado. Restaurar/provisionar las claves originales; no se inventan ni reemplazan.'''',1;
DECLARE @altas int=0,@correos int=0,@gestores int=0,@legados int=0,@grupos int=0,@perfiles int=0,@miembros int=0,@reglas int=0,@opciones int=0;
DECLARE @codigo varchar(100),@id int,@nuevo bit,@nombre nvarchar(100),@dni varchar(8),@correo varchar(100),@externo bit;
DECLARE personas CURSOR LOCAL FAST_FORWARD FOR SELECT m.Codigo,m.Id,m.Nuevo,p.Nombre,p.Dni,p.Correo,p.EsExterno FROM #Mapa m JOIN #P p ON p.Codigo=m.Codigo ORDER BY p.Fila;
OPEN personas;
FETCH NEXT FROM personas INTO @codigo,@id,@nuevo,@nombre,@dni,@correo,@externo;
WHILE @@FETCH_STATUS=0
BEGIN
 IF @nuevo=1
 BEGIN
  -- Veinte caracteres aleatorios; nunca se devuelven ni se escriben en auditoria.
  DECLARE @clave nvarchar(20)=CONVERT(varchar(20),CRYPT_GEN_RANDOM(10),2),@cifrado varbinary(max)=NULL;
  EXEC dbo.usp_EncryptText @clave,@cifrado OUTPUT;
  IF @cifrado IS NULL THROW 51224,''''No se pudo cifrar la clave inicial. No se aplica el lote.'''',1;
  INSERT dbo.UserRepresentante(Nombre,Dni,Correo_Corporativo,Password,CodigoTrabajador,EsExterno) VALUES(@nombre,@dni,@correo,@cifrado,@codigo,@externo);
  SET @id=CONVERT(int,SCOPE_IDENTITY());SET @altas+=1;
  UPDATE #Mapa SET Id=@id WHERE Codigo=@codigo;
  SET @clave=NULL;SET @cifrado=NULL;
 END;
 FETCH NEXT FROM personas INTO @codigo,@id,@nuevo,@nombre,@dni,@correo,@externo;
END;
CLOSE personas;DEALLOCATE personas;
DECLARE @adminNombre nvarchar(100),@adminDni varchar(8),@adminCorreo varchar(100),@altasAdmins int=0;
DECLARE administradores CURSOR LOCAL FAST_FORWARD FOR SELECT Nombre,Dni,Correo FROM #Admins WHERE Crear=1 ORDER BY Orden;
OPEN administradores;FETCH NEXT FROM administradores INTO @adminNombre,@adminDni,@adminCorreo;
WHILE @@FETCH_STATUS=0
BEGIN
 DECLARE @claveAdmin nvarchar(20)=CONVERT(varchar(20),CRYPT_GEN_RANDOM(10),2),@cifradoAdmin varbinary(max)=NULL;
 EXEC dbo.usp_EncryptText @claveAdmin,@cifradoAdmin OUTPUT;
 IF @cifradoAdmin IS NULL THROW 51224,''''No se pudo cifrar la clave inicial administrativa. No se aplica el lote.'''',1;
 INSERT dbo.UserRepresentante(Nombre,Dni,Correo_Corporativo,Password,EsExterno) VALUES(@adminNombre,@adminDni,@adminCorreo,@cifradoAdmin,0);
 SET @altasAdmins+=1;SET @claveAdmin=NULL;SET @cifradoAdmin=NULL;
 FETCH NEXT FROM administradores INTO @adminNombre,@adminDni,@adminCorreo;
END;
CLOSE administradores;DEALLOCATE administradores;
IF @Actor IS NULL SELECT @Actor=RepresentanteId FROM dbo.UserRepresentante WHERE Dni=@DniActor AND Activo=1;
IF @ActorInicial=1
BEGIN
 IF @Actor IS NULL OR NOT EXISTS(SELECT 1 FROM dbo.UserRepresentante WHERE RepresentanteId=@Actor AND Dni=@DniActor AND Activo=1)
  THROW 51217,''''No se pudo identificar al primer administrador solicitado.'''',1;
 UPDATE dbo.UserRepresentante SET EsAdmin=1 WHERE RepresentanteId=@Actor AND EsAdmin=0;
 INSERT dbo.RepresentanteConfiguracionAuditoria(ActorRepresentanteId,Entidad,Clave,DespuesJson)
 VALUES(@Actor,''''administrador'''',CONVERT(varchar(80),@Actor),(SELECT @Actor RepresentanteId,@DniActor Dni,ORIGINAL_LOGIN() LoginSql,''''Primer administrador explicito del Update'''' Origen FOR JSON PATH,WITHOUT_ARRAY_WRAPPER));
END;
IF NOT EXISTS(SELECT 1 FROM dbo.UserRepresentante WHERE RepresentanteId=@Actor AND Activo=1 AND EsAdmin=1)
 THROW 51217,''''El actor no tiene permiso administrativo vigente.'''',1;
CREATE TABLE #AdminsElevados(Id int PRIMARY KEY);
UPDATE u SET EsAdmin=1 OUTPUT inserted.RepresentanteId INTO #AdminsElevados
 FROM dbo.UserRepresentante u JOIN #Admins a ON a.Dni=u.Dni AND LOWER(a.Correo)=LOWER(u.Correo_Corporativo)
 WHERE u.Activo=1 AND u.EsAdmin=0;
INSERT dbo.RepresentanteConfiguracionAuditoria(ActorRepresentanteId,Entidad,Clave,DespuesJson)
 SELECT @Actor,''''administrador'''',CONVERT(varchar(80),e.Id),
 (SELECT e.Id RepresentanteId,u.Correo_Corporativo Correo,CONVERT(bit,1) EsAdmin,ORIGINAL_LOGIN() LoginSql,''''Administrador inicial solicitado'''' Origen FOR JSON PATH,WITHOUT_ARRAY_WRAPPER)
 FROM #AdminsElevados e JOIN dbo.UserRepresentante u ON u.RepresentanteId=e.Id;
SELECT u.RepresentanteId,u.Nombre,u.Correo_Corporativo,u.EsAdmin FROM dbo.UserRepresentante u
 JOIN #Admins a ON a.Dni=u.Dni AND LOWER(a.Correo)=LOWER(u.Correo_Corporativo) ORDER BY a.Orden;
UPDATE u SET Correo_Corporativo=p.Correo FROM dbo.UserRepresentante u JOIN #Mapa m ON m.Id=u.RepresentanteId JOIN #P p ON p.Codigo=m.Codigo WHERE m.CorregirCorreo=1;
SET @correos=@@ROWCOUNT;
UPDATE u SET CodigoTrabajador=p.Codigo FROM dbo.UserRepresentante u JOIN #Mapa m ON m.Id=u.RepresentanteId JOIN #P p ON p.Codigo=m.Codigo WHERE u.CodigoTrabajador IS NULL;
INSERT dbo.CodeRepresentante(RepresentanteId,Cosabcli)
 SELECT m.Id,r.Cosabcli FROM #Mapa m JOIN #Referencias r ON r.Codigo=m.Codigo WHERE m.Nuevo=1
 AND NOT EXISTS(SELECT 1 FROM dbo.CodeRepresentante cr WITH(UPDLOCK,HOLDLOCK) WHERE cr.RepresentanteId=m.Id AND cr.Cosabcli=r.Cosabcli);
INSERT dbo.RepresentanteGestor(RepresentanteId,CodigoGestor,ModificadoPorId)
 SELECT m.Id,g.CodigoGestor,@Actor FROM #UG g JOIN #Mapa m ON m.Fila=g.Fila
 WHERE NOT EXISTS(SELECT 1 FROM dbo.RepresentanteGestor r WITH(UPDLOCK,HOLDLOCK) WHERE r.RepresentanteId=m.Id AND r.CodigoGestor=g.CodigoGestor);
SET @gestores=@@ROWCOUNT;
INSERT dbo.RepresentanteGestor(RepresentanteId,CodigoGestor,ModificadoPorId)
 SELECT l.Id,l.Codigo,@Actor FROM #Legado l
 WHERE NOT EXISTS(SELECT 1 FROM dbo.RepresentanteGestor r WITH(UPDLOCK,HOLDLOCK) WHERE r.RepresentanteId=l.Id AND r.CodigoGestor=l.Codigo);
SET @legados=@@ROWCOUNT;

DECLARE @gNombre nvarchar(100),@gPadre nvarchar(100),@gGlobal bit,@gId int,@gPadreId int;
DECLARE grupos CURSOR LOCAL FAST_FORWARD FOR SELECT Nombre,Padre,[Global] FROM #G ORDER BY Orden;
OPEN grupos;FETCH NEXT FROM grupos INTO @gNombre,@gPadre,@gGlobal;
WHILE @@FETCH_STATUS=0
BEGIN
 SELECT @gId=Id FROM #G WHERE Nombre=@gNombre;
 SET @gPadreId=NULL;IF @gPadre IS NOT NULL SELECT @gPadreId=Id FROM #G WHERE Nombre=@gPadre;
 IF @gId<0
 BEGIN
  INSERT dbo.GrupoRepresentante(Nombre,GrupoPadreId,PuedeConsultarTodosClientes,ModificadoPorId) VALUES(@gNombre,@gPadreId,@gGlobal,@Actor);
  SET @gId=CONVERT(int,SCOPE_IDENTITY());SET @grupos+=1;
 END
 ELSE
  UPDATE dbo.GrupoRepresentante SET GrupoPadreId=@gPadreId,PuedeConsultarTodosClientes=@gGlobal,ModificadoPorId=@Actor,FechaModificacionUtc=SYSUTCDATETIME()
  WHERE GrupoId=@gId AND (ISNULL(GrupoPadreId,-1)<>ISNULL(@gPadreId,-1) OR PuedeConsultarTodosClientes<>@gGlobal);
 UPDATE #G SET Id=@gId,IdPadre=@gPadreId WHERE Nombre=@gNombre;
 FETCH NEXT FROM grupos INTO @gNombre,@gPadre,@gGlobal;
END;
CLOSE grupos;DEALLOCATE grupos;
INSERT dbo.GrupoRepresentanteMiembro(GrupoId,RepresentanteId,IncluyeDescendientes,ModificadoPorId)
 SELECT g.Id,u.Id,m.Descendientes,@Actor FROM #Miembros m JOIN #G g ON g.Nombre=m.GrupoNombre JOIN #Mapa u ON u.Codigo=m.Codigo
 WHERE NOT EXISTS(SELECT 1 FROM dbo.GrupoRepresentanteMiembro c WITH(UPDLOCK,HOLDLOCK) WHERE c.GrupoId=g.Id AND c.RepresentanteId=u.Id);
SET @miembros=@@ROWCOUNT;
UPDATE c SET IncluyeDescendientes=1,ModificadoPorId=@Actor,FechaModificacionUtc=SYSUTCDATETIME()
 FROM dbo.GrupoRepresentanteMiembro c JOIN #G g ON g.Id=c.GrupoId JOIN #Miembros m ON m.GrupoNombre=g.Nombre JOIN #Mapa u ON u.Codigo=m.Codigo AND u.Id=c.RepresentanteId
 WHERE m.Descendientes=1 AND c.IncluyeDescendientes=0;
INSERT dbo.RepresentantePerfilRenta(RepresentanteId,TipoRenta,EsAsesor,EsOperador,ModificadoPorId)
 SELECT m.Id,v.Renta,v.Asesor,v.Operador,@Actor FROM #Mapa m JOIN #P p ON p.Codigo=m.Codigo CROSS APPLY(VALUES(''''RV'''',p.AsesorRv,p.OperadorRv),(''''RF'''',p.AsesorRf,p.OperadorRf)) v(Renta,Asesor,Operador)
 WHERE NOT EXISTS(SELECT 1 FROM dbo.RepresentantePerfilRenta c WITH(UPDLOCK,HOLDLOCK) WHERE c.RepresentanteId=m.Id AND c.TipoRenta=v.Renta);
SET @perfiles=@@ROWCOUNT;
DECLARE @rRenta char(2),@rAccion varchar(20),@rModo varchar(7),@rId int,@rTitular int;
DECLARE reglas CURSOR LOCAL FAST_FORWARD FOR SELECT r.Codigo,m.Id,r.Renta,r.Accion,r.Modo,r.ReglaId FROM #R r JOIN #Mapa m ON m.Codigo=r.Codigo WHERE r.Diferida=0 ORDER BY m.Fila,r.Renta,r.Accion;
OPEN reglas;FETCH NEXT FROM reglas INTO @codigo,@rTitular,@rRenta,@rAccion,@rModo,@rId;
WHILE @@FETCH_STATUS=0
BEGIN
 IF @rId IS NULL
 BEGIN
  INSERT dbo.ReglaResponsable(TitularRepresentanteId,TipoRenta,Accion,ModoResolucion,ModificadoPorId) VALUES(@rTitular,@rRenta,@rAccion,@rModo,@Actor);
  SET @rId=CONVERT(int,SCOPE_IDENTITY());SET @reglas+=1;
  IF @rModo=''''LISTA''''
  BEGIN
   INSERT dbo.ReglaResponsableOpcion(ReglaId,ResponsableRepresentanteId)
    SELECT @rId,m.Id FROM #O o JOIN #Mapa m ON m.Codigo=o.Responsable WHERE o.Codigo=@codigo AND o.Renta=@rRenta AND o.Accion=@rAccion;
   SET @opciones+=@@ROWCOUNT;
  END;
  UPDATE #R SET ReglaId=@rId WHERE Codigo=@codigo AND Renta=@rRenta AND Accion=@rAccion;
 END;
 FETCH NEXT FROM reglas INTO @codigo,@rTitular,@rRenta,@rAccion,@rModo,@rId;
END;
CLOSE reglas;DEALLOCATE reglas;
INSERT dbo.RepresentanteConfiguracionAuditoria(ActorRepresentanteId,Entidad,Clave,DespuesJson)
 VALUES(@Actor,''''actualizacion_consolidada'''',JSON_VALUE(@Lote,''''$.Fingerprint''''),
 (SELECT ORIGINAL_LOGIN() LoginSql,@Actor ActorRepresentanteId,@altas UsuariosAgregados,@altasAdmins AdministradoresAgregados,@correos CorreosCorregidos,@gestores GestoresExcelAgregados,@legados GestoresLegadosAgregados,
 @grupos GruposAgregados,@miembros MiembrosAgregados,@perfiles PerfilesAgregados,@reglas ReglasAgregadas,@opciones OpcionesAgregadas,
 (SELECT Codigo,Nombre,''''CONTROL_EN_NOMBRE_OPERSAB'''' Observacion FROM #S WHERE ControlEnNombre=1 FOR JSON PATH) ObservacionesOrigen,JSON_QUERY(@Lote) Lote FOR JSON PATH,WITHOUT_ARRAY_WRAPPER));
SELECT ''''APLICADO'''' Resultado,@Actor ActorRepresentanteId,@altas UsuariosAgregados,@altasAdmins AdministradoresAgregados,@correos CorreosCorregidos,@gestores GestoresExcelAgregados,@legados GestoresLegadosAgregados,
 @grupos GruposAgregados,@miembros MiembrosAgregados,@perfiles PerfilesAgregados,@reglas ReglasAgregadas,@opciones OpcionesAgregadas;
'',N''@Actor int,@DniActor varchar(8),@ActorInicial bit,@Lote nvarchar(max)'',@Actor,@DniActor,@ActorInicial,@Lote;
',N'@Aplicar bit,@Origen sysname,@Lote nvarchar(max),@Actor int,@PrimerDni varchar(8),@Conservar bit',@Aplicar,@OpersabDatabase,@Lote,@ActorRepresentanteId,@DniPrimerAdministrador,@ConservarCarterasFueraExcel;
COMMIT TRANSACTION;
END TRY
BEGIN CATCH
 IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
 THROW;
END CATCH;
