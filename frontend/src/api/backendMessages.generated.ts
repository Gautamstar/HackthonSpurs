// Generated from the public backend message catalogs; do not edit.
type Row = readonly [string, string, string];
const messages: ReadonlyMap<string, Row> = new Map<string, Row>([
  ["invalid_work_continuation_request", ["Check the continuation target and version.", "Comprueba el destino y la versión de la tarea.", "Vérifiez la cible et la version de la tâche."]],
  ["work_continuation_body_too_large", ["The continuation request exceeds its size limit.", "La solicitud para guardar la tarea supera el límite de tamaño.", "La demande de reprise dépasse la taille autorisée."]],
  ["work_continuation_version_conflict", ["Your saved task changed. Reload it before saving again.", "La tarea guardada cambió. Vuelve a cargarla antes de guardar.", "La tâche enregistrée a changé. Rechargez-la avant de l’enregistrer."]],
  ["work_continuation_operation_conflict", ["This continuation operation ID was used for a different request.", "Este identificador de operación ya se usó para otra solicitud.", "Cet identifiant de reprise a déjà été utilisé pour une autre demande."]],
  ["work_continuation_target_unavailable", ["This task is no longer available at the selected source and version.", "Esta tarea ya no está disponible en la fuente y versión seleccionadas.", "Cette tâche n’est plus disponible pour la source et la version sélectionnées."]],
  ["invalid_proof_case", ["Select one exact proof case and one supported action.", "Selecciona un caso de prueba exacto y una acción compatible.", "Sélectionnez un dossier de preuve exact et une action prise en charge."]],
  ["proof_case_disabled", ["Scoped proof writes are disabled.", "Las escrituras de prueba por ámbito están desactivadas.", "Les écritures de preuves délimitées sont désactivées."]],
  ["proof_case_changed", ["This proof case changed. Reopen it before making another decision.", "Este caso cambió. Vuelve a abrirlo antes de decidir.", "Ce dossier a changé. Rouvrez-le avant de prendre une autre décision."]],
  ["proof_case_unavailable", ["The exact material, source or decision cannot support this action.", "El material, la fuente o la decisión exacta no admite esta acción.", "Le matériau, la source ou la décision exacte ne permet pas cette action."]],
  ["invalid_request", ["Select a non-empty document and try again.", "Selecciona un documento que no esté vacío y vuelve a intentarlo.", "Sélectionnez un document non vide, puis réessayez."]],
  ["invalid_document_inventory_request", ["Check the document inventory page limits and try again.", "Verifica los límites de página del inventario de documentos e inténtalo de nuevo.", "Vérifiez les limites de pagination de l’inventaire des documents, puis réessayez."]],
  ["invalid_review_request", ["Check the assertion, review fields and page limits and try again.", "Verifica la afirmación, los campos de revisión y los límites de página e inténtalo de nuevo.", "Vérifiez l’assertion, les champs de révision et la taille de la page, puis réessayez."]],
  ["review_assertion_not_found", ["This assertion was not found in the requested receipt.", "No se encontró esta afirmación en el documento solicitado.", "Cette assertion est introuvable dans le document demandé."]],
  ["review_source_unresolved", ["A missing or conflicting source cannot be accepted or corrected as known.", "Una fuente ausente o contradictoria no puede aceptarse ni corregirse como conocida.", "Une source manquante ou contradictoire ne peut être acceptée ni corrigée comme une valeur connue."]],
  ["review_version_conflict", ["This assertion has changed. Reload the latest review before saving.", "La afirmación cambió. Vuelve a cargar la última revisión antes de guardar.", "Cette assertion a changé. Rechargez la dernière révision avant d’enregistrer."]],
  ["review_operation_conflict", ["This review operation ID was used for a different request.", "Este ID de operación de revisión ya se utilizó para otra solicitud.", "Cet identifiant d’opération de révision a été utilisé pour une autre requête."]],
  ["review_body_too_large", ["The review request exceeds the size limit.", "La solicitud de revisión supera el tamaño permitido.", "La requête de révision dépasse la taille autorisée."]],
  ["invalid_product_request", ["Check the product line, source selection, reason and page limits.", "Revisa la línea de producto, la fuente, el motivo y los límites de página.", "Vérifiez la ligne de produit, la source, le motif et les limites de page."]],
  ["product_line_not_found", ["The private product line was not found.", "No se encontró la línea privada de producto.", "La ligne de produit privée est introuvable."]],
  ["product_line_exists", ["A baseline already exists for this product and line.", "Ya existe una referencia para este producto y línea.", "Une référence existe déjà pour ce produit et cette ligne."]],
  ["product_source_unconfirmed", ["One physically located source row with complete matching reviewed keys is required.", "Se requiere una fila localizada con claves revisadas completas y coincidentes.", "Une ligne source localisée avec des identifiants vérifiés et concordants est requise."]],
  ["product_version_conflict", ["The evidence or reliance version changed. Reload before saving.", "Cambió la versión de la evidencia o la decisión. Actualiza antes de guardar.", "La version de la preuve ou de la décision a changé. Actualisez avant d’enregistrer."]],
  ["product_operation_conflict", ["This operation ID was used for a different product request.", "Este identificador de operación se usó para otra solicitud de producto.", "Cet identifiant d’opération a été utilisé pour une autre demande de produit."]],
  ["product_link_conflict", ["This original document is already associated with the product line.", "Este documento original ya está asociado con la línea de producto.", "Ce document original est déjà associé à la ligne de produit."]],
  ["product_link_limit", ["The product line has reached its source association limit.", "La línea de producto alcanzó su límite de asociaciones.", "La ligne de produit a atteint sa limite d’associations."]],
  ["product_reliance_unavailable", ["The selected value has no eligible current proof on this basis.", "El valor seleccionado no tiene evidencia actual admisible en esta base.", "La valeur choisie n’a pas de preuve admissible actuelle sur cette base."]],
  ["product_body_too_large", ["The product request exceeds the size limit.", "La solicitud de producto supera el tamaño permitido.", "La demande de produit dépasse la taille autorisée."]],
  ["invalid_document_id", ["Invalid document ID.", "El identificador del documento no es válido.", "L’identifiant du document n’est pas valide."]],
  ["document_not_found", ["This document ID is unknown.", "No se reconoce este identificador de documento.", "Cet identifiant de document est inconnu."]],
  ["idempotency_conflict", ["This upload key was already used for a different file. Upload it again as a new submission.", "Esta clave de carga ya se usó para otro archivo. Inicia una nueva carga.", "Cette clé de téléversement a déjà été utilisée pour un autre fichier. Lancez un nouveau téléversement."]],
  ["index_not_ready", ["No completed or failed OCR index is available to rebuild.", "No hay ningún índice OCR completado o fallido que se pueda regenerar.", "Aucun index OCR terminé ou en échec ne peut être reconstruit."]],
  ["result_not_ready", ["The reading is not finished yet.", "La lectura aún no ha terminado.", "La lecture n’est pas encore terminée."]],
  ["processing_failed", ["Reading this document failed. Open the original to review it by hand.", "No se pudo leer este documento. Abre el original para revisarlo manualmente.", "La lecture de ce document a échoué. Ouvrez l’original pour le vérifier manuellement."]],
  ["file_too_large", ["This file is larger than the configured upload limit.", "El archivo supera el límite de carga configurado.", "Le fichier dépasse la limite de téléversement configurée."]],
  ["unsupported_media_type", ["This file could not be read in its declared format. Export it to PDF and try again.", "No se pudo leer este archivo en el formato indicado. Expórtalo a PDF y vuelve a intentarlo.", "Ce fichier n’a pas pu être lu dans le format indiqué. Exportez-le en PDF, puis réessayez."]],
  ["ocr_disabled", ["OCR is disabled. Start the local SPUR stack or use a local upload.", "El OCR está deshabilitado. Inicia los servicios locales de SPUR o usa una carga local.", "L’OCR est désactivé. Démarrez les services SPUR locaux ou utilisez le téléversement local."]],
  ["service_unavailable", ["Service temporarily unavailable.", "El servicio no está disponible temporalmente.", "Le service est temporairement indisponible."]],
  ["authentication_required", ["Sign in to access the workspace.", "Inicia sesión para acceder al espacio de trabajo.", "Connectez-vous pour accéder à l’espace de travail."]],
  ["invalid_credentials", ["Invalid username or password.", "El nombre de usuario o la contraseña no son correctos.", "Le nom d’utilisateur ou le mot de passe est incorrect."]],
  ["forbidden", ["Your role does not allow this action.", "Tu rol no permite esta acción.", "Votre rôle ne permet pas cette action."]],
  ["workspace_request_required", ["The workspace request header is required.", "Falta la cabecera de solicitud del espacio de trabajo.", "L’en-tête de requête de l’espace de travail est requis."]],
  ["login_rate_limited", ["Too many sign-in attempts. Wait a minute and try again.", "Demasiados intentos de inicio de sesión. Espera un minuto y vuelve a intentarlo.", "Trop de tentatives de connexion. Attendez une minute, puis réessayez."]],
  ["judge_upload_rate_limited", ["The evaluation upload limit has been reached.", "Se alcanzó el límite de cargas de la evaluación.", "La limite de téléversements pour l’évaluation a été atteinte."]],
  ["invalid_auth_request", ["Check the account fields and try again.", "Revisa los datos de la cuenta y vuelve a intentarlo.", "Vérifiez les renseignements du compte, puis réessayez."]],
  ["user_not_found", ["User not found.", "No se encontró el usuario.", "L’utilisateur est introuvable."]],
  ["username_taken", ["That username is already in use.", "Ese nombre de usuario ya está en uso.", "Ce nom d’utilisateur est déjà pris."]],
  ["last_active_admin", ["The workspace must keep at least one active administrator.", "El espacio de trabajo debe conservar al menos un administrador activo.", "L’espace de travail doit conserver au moins un administrateur actif."]],
  ["self_lockout", ["You cannot deactivate your own account or remove your own admin role.", "No puedes desactivar tu propia cuenta ni quitarte el rol de administrador.", "Vous ne pouvez pas désactiver votre propre compte ni retirer votre propre rôle d’administrateur."]],
  ["invalid_search", ["Provide a query of 1 to 1000 characters and a result limit of 1 to 50.", "Escribe una consulta de entre 1 y 1000 caracteres y elige entre 1 y 50 resultados.", "Saisissez une recherche de 1 à 1000 caractères et choisissez entre 1 et 50 résultats."]],
  ["embeddings_not_configured", ["Semantic search is not enabled.", "La búsqueda semántica no está habilitada.", "La recherche sémantique n’est pas activée."]],
  ["embedding_provider_timeout", ["The semantic search provider timed out.", "Se agotó el tiempo de espera del proveedor de búsqueda semántica.", "Le fournisseur de recherche sémantique n’a pas répondu à temps."]],
  ["embedding_provider_unavailable", ["The semantic search provider is temporarily unavailable.", "El proveedor de búsqueda semántica no está disponible temporalmente.", "Le fournisseur de recherche sémantique est temporairement indisponible."]],
  ["embedding_provider_rejected", ["The semantic search provider could not process the request.", "El proveedor de búsqueda semántica no pudo procesar la solicitud.", "Le fournisseur de recherche sémantique n’a pas pu traiter la requête."]],
  ["embedding_response_invalid", ["The semantic search provider could not process the request.", "El proveedor de búsqueda semántica no pudo procesar la solicitud.", "Le fournisseur de recherche sémantique n’a pas pu traiter la requête."]],
  ["invalid_reader_request", ["The reader request has invalid headers.", "La solicitud enviada al lector contiene cabeceras no válidas.", "La requête envoyée au lecteur contient des en-têtes non valides."]],
  ["unsupported_image_type", ["The reader requires a supported page image.", "El lector requiere una imagen de página en un formato compatible.", "Le lecteur nécessite une image de page dans un format pris en charge."]],
  ["length_required", ["A page content length is required.", "Se requiere la longitud del contenido de la página.", "La longueur du contenu de la page est requise."]],
  ["image_too_large", ["The page image exceeds the reader limit.", "La imagen de la página supera el límite del lector.", "L’image de la page dépasse la limite du lecteur."]],
  ["empty_image", ["The page image is empty.", "La imagen de la página está vacía.", "L’image de la page est vide."]],
  ["incomplete_image", ["The page image was not received completely.", "La imagen de la página no se recibió por completo.", "L’image de la page n’a pas été reçue en entier."]],
  ["invalid_reader_result", ["The reader returned an invalid or incomplete result.", "El lector devolvió un resultado no válido o incompleto.", "Le lecteur a renvoyé un résultat incomplet ou non valide."]],
  ["reader_credentials_rejected", ["The OCR provider rejected the server credentials.", "El proveedor de OCR rechazó las credenciales del servidor.", "Le fournisseur OCR a refusé les identifiants du serveur."]],
  ["reader_request_rejected", ["The OCR provider rejected the page request.", "El proveedor de OCR rechazó la solicitud de lectura de la página.", "Le fournisseur OCR a refusé la demande de lecture de la page."]],
  ["reader_timeout", ["The reader timed out.", "Se agotó el tiempo de espera del lector.", "Le lecteur n’a pas répondu à temps."]],
  ["reader_unavailable", ["The reader is temporarily unavailable.", "El lector no está disponible temporalmente.", "Le lecteur est temporairement indisponible."]],
  ["reader_rejected", ["The reader rejected the request without a recognized cause.", "El lector rechazó la solicitud sin indicar una causa reconocida.", "Le lecteur a refusé la requête sans indiquer de cause reconnue."]],
  ["original_mismatch", ["The stored original does not match its receipt.", "El original almacenado no coincide con su comprobante.", "L’original conservé ne correspond pas à son reçu."]],
  ["original_unavailable", ["The stored original is unavailable.", "El original almacenado no está disponible.", "L’original conservé n’est pas disponible."]],
  ["document_timeout", ["The document processing deadline was reached.", "Se agotó el plazo para procesar el documento.", "Le délai de traitement du document a expiré."]],
  ["unsupported_document", ["The document cannot be converted to a supported format.", "No se puede convertir el documento a un formato compatible.", "Le document ne peut pas être converti dans un format pris en charge."]],
  ["document_not_renderable", ["This document could not be printed. Export an unlocked PDF and try again.", "No se pudo imprimir el documento. Expórtalo como PDF sin protección y vuelve a intentarlo.", "L’impression du document a échoué. Exportez-le au format PDF sans protection, puis réessayez."]],
  ["too_many_pages", ["This document exceeds 20 printed pages. Split it into smaller PDFs and send them separately.", "Este documento supera las 20 páginas impresas. Divídelo en archivos PDF más pequeños y envíalos por separado.", "Ce document dépasse 20 pages imprimées. Divisez-le en fichiers PDF plus courts et envoyez-les séparément."]],
  ["renderer_unavailable", ["The document converter is unavailable.", "El conversor de documentos no está disponible.", "Le convertisseur de documents n’est pas disponible."]],
  ["lease_expired", ["The final document lease expired.", "Venció el plazo del último intento de procesamiento del documento.", "Le délai du dernier traitement du document a expiré."]],
  ["index_lease_expired", ["The final index lease expired.", "Venció el plazo del último intento de indexación.", "Le délai de la dernière indexation a expiré."]],
  ["index_source_invalid", ["The stored reading cannot be indexed.", "No se puede indexar la lectura almacenada.", "La lecture conservée ne peut pas être indexée."]],
  ["no_readable_text", ["No text was returned for this page. Review the original.", "No se obtuvo texto de esta página. Revisa el original.", "Aucun texte n’a été obtenu pour cette page. Vérifiez l’original."]],
  ["fixture_mismatch", ["The supplied bytes do not match the synthetic fixture.", "Los datos recibidos no coinciden con el archivo sintético de prueba.", "Les données reçues ne correspondent pas au fichier synthétique de test."]],
  ["invalid_fixture_request", ["The synthetic reader request headers are invalid.", "Las cabeceras de la solicitud enviada al lector de prueba no son válidas.", "Les en-têtes de la requête envoyée au lecteur de test ne sont pas valides."]],
  ["unsupported_fixture", ["The synthetic reader requires its allowlisted CSV fixture.", "El lector sintético requiere el archivo CSV de prueba autorizado.", "Le lecteur synthétique nécessite le fichier CSV de test autorisé."]],
  ["ocr_page_over_budget", ["This page could not be prepared within the OCR image budget. No request was sent for this page.", "No se pudo preparar esta página dentro del límite de tamaño de imagen del OCR. No se envió ninguna solicitud para esta página.", "Cette page n’a pas pu être préparée dans la limite de taille des images OCR. Aucune requête n’a été envoyée pour cette page."]],
  ["ocr_json_over_budget", ["The serialized OCR request exceeds the configured JSON budget. This page was not sent.", "La solicitud OCR serializada supera el límite de tamaño JSON configurado. Esta página no se envió.", "La requête OCR sérialisée dépasse la limite de taille JSON configurée. Cette page n’a pas été envoyée."]],
  ["unreadable_region", ["An area could not be read. Inspect the original page.", "No se pudo leer una zona. Revisa la página original.", "Une zone est illisible. Vérifiez la page originale."]],
  ["candidate_projection_over_budget", ["The reading exceeds the candidate projection limits. Review the original reading.", "La lectura supera los límites de extracción de campos. Revisa la lectura original.", "La lecture dépasse les limites d’extraction des champs. Consultez la lecture originale."]],
  ["ocr_record_boundaries_unverified", ["OCR did not verify record boundaries on this page. Review the original before treating any lines or fields as part of the same record.", "El OCR no verificó los límites entre registros de esta página. Revisa el original antes de atribuir líneas o campos al mismo registro.", "L’OCR n’a pas vérifié les limites entre les enregistrements de cette page. Consultez l’original avant d’attribuer des lignes ou champs au même enregistrement."]],
  ["workbook_unreadable", ["This XLSX could not be read locally. Review the original or export an inert XLSX and try again.", "No se pudo leer el XLSX localmente. Revisa el original o exporta una copia sin componentes activos.", "Impossible de lire ce XLSX localement. Vérifiez l’original ou exportez une copie sans composants actifs."]],
  ["csv_unreadable", ["This file does not contain readable UTF-8 CSV using commas and valid quoting.", "El archivo no contiene CSV UTF-8 legible con comas y comillas válidas.", "Le fichier ne contient pas de CSV UTF-8 lisible avec des virgules et des guillemets valides."]],
  ["csv_over_budget", ["The native CSV reading exceeds the supported file, cell or text limits.", "La lectura nativa del CSV supera los límites de archivo, celdas o texto.", "La lecture native du CSV dépasse les limites de fichier, de cellules ou de texte."]],
  ["csv_no_values", ["The CSV contains no nonempty field values.", "El CSV no contiene campos con valores no vacíos.", "Le CSV ne contient aucune valeur de champ non vide."]],
  ["workbook_over_budget", ["This workbook is too large to read locally. Split it into smaller workbooks or review the original.", "El libro es demasiado grande para la lectura local. Divídelo o revisa el original.", "Le classeur est trop volumineux pour une lecture locale. Divisez-le ou consultez l’original."]],
  ["workbook_no_values", ["No nonempty stored values were found in this visible worksheet. Missing formula caches were not calculated.", "Esta hoja visible no contiene valores almacenados no vacíos. No se calcularon las fórmulas sin resultado almacenado.", "Cette feuille visible ne contient aucune valeur non vide enregistrée. Les formules sans résultat en cache n’ont pas été calculées."]],
  ["workbook_sheet_skipped", ["This hidden worksheet was not read.", "Esta hoja oculta no se leyó.", "Cette feuille masquée n’a pas été lue."]],
  ["hs_chat_not_configured", ["HS suggestions are not enabled.", "Las sugerencias de códigos SA no están habilitadas.", "Les suggestions de codes SH ne sont pas activées."]],
  ["hs_suggestion_error", ["The classification provider could not return usable suggestions.", "El proveedor de clasificación no pudo devolver sugerencias utilizables.", "Le fournisseur de classification n’a pas pu fournir de suggestions utilisables."]],
  ["audit_chat_not_configured", ["Audit suggestions are not enabled.", "Las sugerencias de auditoría no están habilitadas.", "Les suggestions d’audit ne sont pas activées."]],
  ["audit_suggestion_error", ["The audit provider could not return usable findings.", "El proveedor de auditoría no pudo devolver resultados utilizables.", "Le fournisseur d’audit n’a pas pu fournir de résultats utilisables."]],
  ["invalid_object_name", ["Invalid object name.", "Nombre de objeto no válido.", "Nom d’objet non valide."]],
  ["storage_not_configured", ["The administrative bucket is not configured.", "El bucket administrativo no está configurado.", "Le compartiment administratif n’est pas configuré."]],
  ["object_not_found", ["Storage object not found.", "No se encontró el objeto.", "Objet de stockage introuvable."]],
  ["invalid_observation_query", ["Check the selected row, version, or page and try again.", "Comprueba la fila, la versión o la página seleccionada y vuelve a intentarlo.", "Vérifiez la ligne, la version ou la page sélectionnée, puis réessayez."]],
  ["observation_row_not_found", ["This row was not found in the selected document.", "No se encontró esta fila en el documento seleccionado.", "Cette ligne est introuvable dans le document sélectionné."]],
  ["observation_version_changed", ["This version is no longer current. Reopen the document to inspect the current result.", "Esta versión ya no es la actual. Abre de nuevo el documento para consultar el resultado actual.", "Cette version a changé. Ouvrez de nouveau le document pour consulter le résultat actuel."]],
  ["invalid_evidence_directory_request", ["Check the evidence filters, page limit or cursor, then try again.", "Verifica los filtros de evidencia, el límite de la página o el cursor y vuelve a intentarlo.", "Vérifiez les filtres de preuve, la taille de page ou le curseur, puis réessayez."]],
]);
const unknown: Row = ["Something went wrong. Try again in a moment.", "Se produjo un error. Vuelve a intentarlo en un momento.", "Une erreur est survenue. Réessayez dans un instant."];

/** Return the column for the supplied language tag; unsupported tags use English. */
function column(language: string): number {
  switch (language.toLowerCase().split("-")[0]) {
    case "es": return 1;
    case "fr": return 2;
    default: return 0;
  }
}

/** Read the known public message for code in language, or leave an unknown warning unclassified. */
export function getKnownBackendMessage(code: string, language: string): string | undefined {
  return messages.get(code)?.[column(language)];
}

/** Read the safe display message for code in language; unrecognized codes have a generic fallback. */
export function getBackendMessage(code: string, language: string): string {
  return getKnownBackendMessage(code, language) ?? unknown[column(language)];
}

// Existing clients without language negotiation keep their English defaults.
export const backendMessages: ReadonlyMap<string, string> = new Map(Array.from(messages, ([code, row]) => [code, row[0]]));
export const unknownProblem = unknown[0];
